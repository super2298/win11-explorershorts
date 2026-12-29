// ExplorerShorts - Registry-Logik (C# 5, damit der in Windows enthaltene Compiler reicht)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ExplorerShorts
{
    public enum Kind { System, Cloud, Own }

    /// <summary>Gespeicherte Wünsche zu einem Eintrag. null = nichts geändert.</summary>
    public class ItemConfig
    {
        public string Id { get; set; }
        public Kind Kind { get; set; }
        public string Clsid { get; set; }
        public string Path { get; set; }
        public string Name { get; set; }
        public string Icon { get; set; }
        public int? Sort { get; set; }
        public bool? Visible { get; set; }
        /// <summary>Steht statt als eigener Eintrag bei den angehefteten Ordnern.</summary>
        public bool InPins { get; set; }
        /// <summary>CLSID des eigenen Eintrags, der einen Cloud-Anbieter-Eintrag vertritt (siehe Nav.Merge).</summary>
        public string Proxy { get; set; }
        // Werte vor der ersten Änderung, für "Zurücksetzen"
        public bool HasOrig { get; set; }
        public string OrigName { get; set; }
        public string OrigIcon { get; set; }
        public int? OrigSort { get; set; }
        public int? OrigPinned { get; set; }
    }

    public class Config
    {
        public bool KeepAlive { get; set; }
        public List<ItemConfig> Items { get; set; }
        public Config() { KeepAlive = true; Items = new List<ItemConfig>(); }

        public static string Dir
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ExplorerShorts"); }
        }
        public static string FilePath { get { return System.IO.Path.Combine(Dir, "config.json"); } }

        public static Config Load()
        {
            if (!File.Exists(FilePath)) return new Config();
            var c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath, Encoding.UTF8));
            if (c == null) c = new Config();
            if (c.Items == null) c.Items = new List<ItemConfig>();
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }

        public ItemConfig Find(string id)
        {
            return Items.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Ein Eintrag, wie er gerade in Windows steht.</summary>
    public class Entry
    {
        public string Id;
        public Kind Kind;
        public string Clsid;
        public string Path;
        public string Name;
        public string Icon;
        public bool Visible;
        public int Sort;
        public bool CanRename;
        /// <summary>Bei Windows als Cloud-Anbieter angemeldet. Solche Einträge schiebt der Explorer immer nach unten.</summary>
        public bool CloudApi;
        public bool Top { get { return Sort < Nav.BottomStart; } }
    }

    public static class Nav
    {
        const string Classes = @"Software\Classes\CLSID\";
        const string ClassesWow = @"Software\Classes\Wow6432Node\CLSID\";
        const string NameSpace = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace";
        const string UserClsid = @"Software\Microsoft\Windows\CurrentVersion\Explorer\CLSID\";
        const string SyncRoots = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager";
        const string HideIcons = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";
        const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string Pinned = "System.IsPinnedToNameSpaceTree";
        const string SortName = "SortOrderIndex";
        public const string AppName = "ExplorerShorts";

        // Start = 0x40, Galerie = 0x41, OneDrive = 0x42: über den angehefteten Ordnern. Ab 0x48: darunter.
        public const int TopEnd = 0x41;
        public const int BottomStart = 0x48;

        public const string ThisPc = "{20D04FE0-3AEA-1069-A2D8-08002B30309D}";

        class Sys { public string Clsid, De; public int Sort; public bool Shown; }
        static readonly Sys[] Known =
        {
            new Sys { Clsid = "{F874310E-B6B7-47DC-BC84-B9E6B38F5903}", De = "Start", Sort = 0x40, Shown = true },
            new Sys { Clsid = "{E88865EA-0E1C-4E20-9AA6-EDCD0212C87C}", De = "Galerie", Sort = 0x41, Shown = true },
            new Sys { Clsid = "{018D5C66-4533-4307-9B53-224DE2ED1FE6}", De = "OneDrive", Sort = 0x42, Shown = false },
            new Sys { Clsid = "{031E4825-7B94-4DC3-B131-E946B44C8DD5}", De = "Bibliotheken", Sort = 0x4F, Shown = false },
            new Sys { Clsid = ThisPc, De = "Dieser PC", Sort = 0x50, Shown = true },
            new Sys { Clsid = "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", De = "Netzwerk", Sort = 0x58, Shown = true },
            new Sys { Clsid = "{B2B4A4D1-2754-4140-A2EB-9A76D9D7CDC6}", De = "Linux", Sort = 0x59, Shown = false },
        };

        static RegistryKey Hkcu() { return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64); }
        static RegistryKey Hklm() { return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64); }

        // ---------- Lesen ----------

        static object Get(RegistryKey root, string path, string name)
        {
            try
            {
                using (var k = root.OpenSubKey(path))
                    return k == null ? null : k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            }
            catch (Exception) { return null; }
        }

        static bool Exists(RegistryKey root, string path)
        {
            try { using (var k = root.OpenSubKey(path)) return k != null; }
            catch (Exception) { return false; }
        }

        static string[] SubKeys(RegistryKey root, string path)
        {
            try { using (var k = root.OpenSubKey(path)) return k == null ? new string[0] : k.GetSubKeyNames(); }
            catch (Exception) { return new string[0]; }
        }

        /// <summary>Wert der Klasse: Benutzer vor Rechner.</summary>
        static object ClassValue(string clsid, string sub, string name)
        {
            using (var u = Hkcu()) using (var m = Hklm())
                return Get(u, Classes + clsid + sub, name) ?? Get(m, @"SOFTWARE\Classes\CLSID\" + clsid + sub, name);
        }

        static bool ClassExists(string clsid)
        {
            using (var m = Hklm()) return Exists(m, @"SOFTWARE\Classes\CLSID\" + clsid);
        }

        static string NormPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            p = Environment.ExpandEnvironmentVariables(p).Replace('/', '\\');
            return p.Length > 3 ? p.TrimEnd('\\') : p;
        }

        static string PathId(string path) { return "path:" + NormPath(path).ToLowerInvariant(); }

        static int SortOf(object v, int fallback) { return v is int ? (int)(short)(int)v : fallback; }

        static string SyncRootFor(string clsid)
        {
            using (var m = Hklm())
                foreach (var s in SubKeys(m, SyncRoots))
                    if (string.Equals(Get(m, SyncRoots + "\\" + s, "NamespaceCLSID") as string, clsid, StringComparison.OrdinalIgnoreCase))
                        return s;
            return null;
        }

        public static List<Entry> Scan()
        {
            var list = new List<Entry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var s in Known)
            {
                seen.Add(s.Clsid);
                if (!ClassExists(s.Clsid) && !(s.Shown && s.De == "Dieser PC")) continue;
                object pin = ClassValue(s.Clsid, "", Pinned);
                string name = s.De;
                using (var u = Hkcu())
                {
                    if (s.Clsid == ThisPc) name = (Get(u, UserClsid + ThisPc, "") as string) ?? name;
                }
                list.Add(new Entry
                {
                    Id = s.Clsid, Kind = Kind.System, Clsid = s.Clsid, Name = name, Icon = null,
                    Visible = pin is int ? (int)pin != 0 : s.Shown,
                    Sort = SortOf(ClassValue(s.Clsid, "", SortName), s.Sort), CanRename = s.Clsid == ThisPc
                });
            }

            var candidates = new List<string>();
            using (var u = Hkcu()) candidates.AddRange(SubKeys(u, NameSpace));
            using (var m = Hklm()) candidates.AddRange(SubKeys(m, NameSpace));
            foreach (var clsid in candidates)
            {
                Guid g;
                if (!Guid.TryParse(clsid, out g) || !seen.Add(clsid)) continue;
                string path = ClassValue(clsid, @"\Instance\InitPropertyBag", "TargetFolderPath") as string;
                object pin = ClassValue(clsid, "", Pinned);
                using (var u = Hkcu())
                {
                    // Nur Ordner-Einträge des Benutzers lassen sich sicher bearbeiten.
                    if (string.IsNullOrEmpty(path) || !(pin is int) || !Exists(u, Classes + clsid)) continue;
                    bool own = (Get(u, NameSpace + "\\" + clsid, "ApplicationName") as string) == AppName;
                    string id = own ? "own:" + clsid : PathId(path);
                    if (!ids.Add(id)) continue;
                    string name = null, icon = null;
                    string root = SyncRootFor(clsid);
                    if (root != null)
                        using (var m = Hklm())
                        {
                            name = Get(m, SyncRoots + "\\" + root, "DisplayNameResource") as string;
                            icon = Get(m, SyncRoots + "\\" + root, "IconResource") as string;
                        }
                    if (string.IsNullOrEmpty(name)) name = Get(u, Classes + clsid, "") as string;
                    if (string.IsNullOrEmpty(icon)) icon = Get(u, Classes + clsid + @"\DefaultIcon", "") as string;
                    if (string.IsNullOrEmpty(name)) name = System.IO.Path.GetFileName(NormPath(path));
                    list.Add(new Entry
                    {
                        Id = id, Kind = own ? Kind.Own : Kind.Cloud, Clsid = clsid, Path = NormPath(path), Name = name, Icon = icon,
                        Visible = (int)pin != 0, Sort = SortOf(ClassValue(clsid, "", SortName), 0x4E), CanRename = true, CloudApi = root != null
                    });
                }
            }
            return Ordered(list);
        }

        static List<Entry> Ordered(List<Entry> list)
        {
            return list.Select((e, i) => new { e, i }).OrderBy(x => x.e.Sort).ThenBy(x => x.i).Select(x => x.e).ToList();
        }

        /// <summary>Wie Scan, fasst aber einen Cloud-Eintrag und seinen Stellvertreter zu einer Zeile zusammen.</summary>
        public static List<Entry> Merge(Config c)
        {
            var list = Scan();
            foreach (var i in c.Items.Where(x => x.Proxy != null))
            {
                var own = list.FirstOrDefault(x => string.Equals(x.Id, "own:" + i.Proxy, StringComparison.OrdinalIgnoreCase));
                var cloud = list.FirstOrDefault(x => string.Equals(x.Id, i.Id, StringComparison.OrdinalIgnoreCase));
                if (own == null) continue;
                list.Remove(own);
                if (cloud == null) continue;
                cloud.Name = own.Name; cloud.Icon = own.Icon; cloud.Sort = own.Sort; cloud.Visible = own.Visible;
            }
            return Ordered(list);
        }

        // Der Explorer erkennt am Ordnerpfad, dass eine Cloud dahintersteckt, und schiebt den Eintrag nach unten.
        // Der Stellvertreter zeigt deshalb auf eine Verknüpfung (Junction) zum selben Ordner.
        // Sie liegt bewusst nicht im Programmordner, damit beim Deinstallieren nichts rekursiv hineinlöscht.
        public static string LinkPath(ItemConfig i)
        {
            string root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExplorerShorts.Links");
            return System.IO.Path.Combine(System.IO.Path.Combine(root, i.Proxy.Trim('{', '}').Substring(0, 8)), System.IO.Path.GetFileName(i.Path.TrimEnd('\\', '/')));
        }

        static bool IsLink(string p)
        {
            try { return Directory.Exists(p) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0; }
            catch (Exception) { return false; }
        }

        public static Action<string, string> MakeLink = (link, target) =>
        {
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c mklink /J \"" + link + "\" \"" + target + "\"")
                { UseShellExecute = false, CreateNoWindow = true });
            p.WaitForExit(10000);
        };

        static void EnsureLink(ItemConfig i)
        {
            string link = LinkPath(i);
            if (IsLink(link)) return;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(link));
            MakeLink(link, i.Path);
            if (!IsLink(link)) throw new IOException("Die Verknüpfung auf den Ordner ließ sich nicht anlegen.");
        }

        /// <summary>Entfernt nur die Verknüpfung, nie den Inhalt des Ordners dahinter.</summary>
        static void DeleteLink(ItemConfig i)
        {
            string link = LinkPath(i);
            if (!IsLink(link)) return;
            Directory.Delete(link, false);
            try { Directory.Delete(System.IO.Path.GetDirectoryName(link), false); } catch (IOException) { }
        }

        static ItemConfig ProxyOf(ItemConfig i)
        {
            return new ItemConfig
            {
                Id = "own:" + i.Proxy, Kind = Kind.Own, Clsid = i.Proxy, Path = IsLink(LinkPath(i)) ? LinkPath(i) : i.Path, Name = i.Name ?? i.OrigName ?? System.IO.Path.GetFileName(i.Path),
                Icon = i.Icon ?? i.OrigIcon, Sort = i.Sort ?? 0x41, Visible = i.Visible ?? true
            };
        }

        // ---------- Schreiben (nur bei echter Abweichung) ----------

        static bool Set(RegistryKey root, string path, string name, object value, RegistryValueKind kind)
        {
            if (object.Equals(Get(root, path, name), value)) return false;
            using (var k = root.CreateSubKey(path)) k.SetValue(name, value, kind);
            return true;
        }

        static bool SetIfKey(RegistryKey root, string path, string name, object value, RegistryValueKind kind)
        {
            return Exists(root, path) && Set(root, path, name, value, kind);
        }

        static void Restore(RegistryKey root, string path, string name, int? value)
        {
            using (var k = root.OpenSubKey(path, true))
            {
                if (k == null) return;
                if (value.HasValue) k.SetValue(name, value.Value, RegistryValueKind.DWord);
                else k.DeleteValue(name, false);
            }
        }

        static bool SetSyncRoot(string clsid, string name, string value)
        {
            string s = SyncRootFor(clsid);
            if (s == null) return false;
            using (var m = Hklm())
            {
                if ((Get(m, SyncRoots + "\\" + s, name) as string) == value) return false;
                using (var k = m.OpenSubKey(SyncRoots + "\\" + s, RegistryKeyPermissionCheck.ReadWriteSubTree,
                                            RegistryRights.SetValue | RegistryRights.QueryValues))
                    k.SetValue(name, value, RegistryValueKind.ExpandString);
            }
            return true;
        }

        public static string CleanName(string s)
        {
            // Ein führendes @ würde Windows als Verweis auf eine DLL lesen, % als Umgebungsvariable.
            return (s ?? "").Replace("%", "").Replace("\r", " ").Replace("\n", " ").Trim().TrimStart('@').Trim();
        }

        static bool WriteName(ItemConfig i, string clsid, string name)
        {
            bool ch = false;
            using (var u = Hkcu())
            {
                if (i.Kind == Kind.System)
                    return clsid == ThisPc && Set(u, UserClsid + ThisPc, "", name, RegistryValueKind.String);
                ch |= SetIfKey(u, Classes + clsid, "", name, RegistryValueKind.String);
                ch |= SetIfKey(u, ClassesWow + clsid, "", name, RegistryValueKind.String);
                ch |= SetIfKey(u, NameSpace + "\\" + clsid, "", name, RegistryValueKind.String);
            }
            return SetSyncRoot(clsid, "DisplayNameResource", name) | ch;
        }

        static bool WriteIcon(ItemConfig i, string clsid, string icon)
        {
            if (i.Kind == Kind.System) return false;
            bool ch = false;
            using (var u = Hkcu())
            {
                ch |= Set(u, Classes + clsid + @"\DefaultIcon", "", icon, RegistryValueKind.String);
                if (Exists(u, ClassesWow + clsid)) ch |= Set(u, ClassesWow + clsid + @"\DefaultIcon", "", icon, RegistryValueKind.String);
            }
            return SetSyncRoot(clsid, "IconResource", icon) | ch;
        }

        static bool WriteDword(ItemConfig i, string clsid, string name, int value)
        {
            using (var u = Hkcu())
            {
                // Bei Windows-eigenen Einträgen legt das nur einen Benutzer-Vorrang an, das Original bleibt unberührt.
                bool ch = Set(u, Classes + clsid, name, value, RegistryValueKind.DWord);
                if (i.Kind != Kind.System) ch |= SetIfKey(u, ClassesWow + clsid, name, value, RegistryValueKind.DWord);
                return ch;
            }
        }

        static bool WriteTarget(ItemConfig i)
        {
            using (var u = Hkcu())
                return Set(u, Classes + i.Clsid + @"\Instance\InitPropertyBag", "TargetFolderPath", i.Path, RegistryValueKind.String) |
                       Set(u, ClassesWow + i.Clsid + @"\Instance\InitPropertyBag", "TargetFolderPath", i.Path, RegistryValueKind.String);
        }

        static void CreateOwn(ItemConfig i)
        {
            using (var u = Hkcu())
            {
                foreach (var b in new[] { Classes + i.Clsid, ClassesWow + i.Clsid })
                {
                    Set(u, b, "", i.Name, RegistryValueKind.String);
                    Set(u, b, Pinned, i.Visible == false ? 0 : 1, RegistryValueKind.DWord);
                    Set(u, b, SortName, i.Sort ?? 0x4E, RegistryValueKind.DWord);
                    Set(u, b + @"\DefaultIcon", "", i.Icon ?? @"%SystemRoot%\system32\imageres.dll,-3", RegistryValueKind.ExpandString);
                    Set(u, b + @"\InProcServer32", "", @"%systemroot%\system32\shell32.dll", RegistryValueKind.ExpandString);
                    Set(u, b + @"\Instance", "CLSID", "{0E5AAE11-A475-4c5b-AB00-C66DE400274E}", RegistryValueKind.String);
                    Set(u, b + @"\Instance\InitPropertyBag", "Attributes", 0x11, RegistryValueKind.DWord);
                    Set(u, b + @"\Instance\InitPropertyBag", "TargetFolderPath", i.Path, RegistryValueKind.String);
                    Set(u, b + @"\ShellFolder", "FolderValueFlags", 0x28, RegistryValueKind.DWord);
                    Set(u, b + @"\ShellFolder", "Attributes", unchecked((int)0xF080004D), RegistryValueKind.DWord);
                }
                Set(u, HideIcons, i.Clsid, 1, RegistryValueKind.DWord);
                Set(u, NameSpace + "\\" + i.Clsid, "ApplicationName", AppName, RegistryValueKind.String);
                Set(u, NameSpace + "\\" + i.Clsid, "", i.Name, RegistryValueKind.String);
            }
        }

        public static void DeleteOwn(string clsid)
        {
            using (var u = Hkcu())
            {
                // Sicherung: nur löschen, was dieses Tool selbst angelegt hat.
                if ((Get(u, NameSpace + "\\" + clsid, "ApplicationName") as string) != AppName) return;
                u.DeleteSubKeyTree(NameSpace + "\\" + clsid, false);
                u.DeleteSubKeyTree(Classes + clsid, false);
                u.DeleteSubKeyTree(ClassesWow + clsid, false);
                using (var k = u.OpenSubKey(HideIcons, true)) if (k != null) k.DeleteValue(clsid, false);
            }
        }

        /// <summary>Merkt sich den Zustand vor der ersten Änderung.</summary>
        public static void Capture(ItemConfig i, Entry e)
        {
            if (i.Kind == Kind.Own) return;
            if (!i.HasOrig)
            {
                using (var u = Hkcu())
                {
                    i.OrigSort = Get(u, Classes + e.Clsid, SortName) as int?;
                    i.OrigPinned = Get(u, Classes + e.Clsid, Pinned) as int?;
                    if (e.Clsid == ThisPc) i.OrigName = Get(u, UserClsid + ThisPc, "") as string;
                }
                if (i.Kind == Kind.Cloud) { i.OrigName = e.Name; i.OrigIcon = e.Icon; }
                i.HasOrig = true;
            }
        }

        static string Resolve(ItemConfig i, List<Entry> now)
        {
            if (i.Kind != Kind.Cloud) return i.Clsid;
            // Nextcloud kann die CLSID neu vergeben, deshalb wird über den Ordnerpfad gesucht.
            var e = now.FirstOrDefault(x => string.Equals(x.Id, i.Id, StringComparison.OrdinalIgnoreCase));
            return e == null ? null : e.Clsid;
        }

        /// <summary>Stellt alle Wünsche her. Gibt zurück, ob etwas geändert werden musste.</summary>
        public static bool Apply(Config c, List<string> errors)
        {
            bool ch = false;
            var now = Scan();
            // Vertreter nur, solange der Client den Ordner wirklich als Cloud-Anbieter angemeldet hat.
            // Konto entfernt oder virtuelle Dateien aus: Vertreter und Verknüpfung verschwinden wieder.
            var active = new HashSet<ItemConfig>();
            foreach (var i in c.Items.Where(x => x.Proxy != null))
                try
                {
                    var e = now.FirstOrDefault(x => string.Equals(x.Id, i.Id, StringComparison.OrdinalIgnoreCase));
                    if (e != null && e.CloudApi && Directory.Exists(i.Path)) { active.Add(i); EnsureLink(i); }
                    else
                    {
                        ch |= now.Any(x => string.Equals(x.Id, "own:" + i.Proxy, StringComparison.OrdinalIgnoreCase));
                        DeleteOwn(i.Proxy);
                        DeleteLink(i);
                    }
                }
                catch (Exception ex) { if (errors != null) errors.Add((i.Name ?? i.Path) + ": " + ex.Message); }
            foreach (var i in c.Items.Concat(active.Select(ProxyOf).ToList()))
            {
                try
                {
                    string clsid = Resolve(i, now);
                    if (clsid == null) continue;
                    if (i.Kind == Kind.Own && !now.Any(x => x.Id == i.Id)) { CreateOwn(i); ch = true; }
                    if (i.Kind == Kind.Own) ch |= WriteTarget(i);
                    if (!string.IsNullOrEmpty(i.Name)) ch |= WriteName(i, clsid, i.Name);
                    if (!string.IsNullOrEmpty(i.Icon)) ch |= WriteIcon(i, clsid, i.Icon);
                    if (i.Sort.HasValue) ch |= WriteDword(i, clsid, SortName, i.Sort.Value);
                    if (active.Contains(i)) ch |= WriteDword(i, clsid, Pinned, 0);
                    else if (i.Proxy != null) ch |= WriteDword(i, clsid, Pinned, i.Visible ?? true ? 1 : 0);
                    else if (i.Visible.HasValue) ch |= WriteDword(i, clsid, Pinned, i.Visible.Value ? 1 : 0);
                }
                catch (Exception ex)
                {
                    if (errors != null) errors.Add((i.Name ?? i.Path ?? i.Id) + ": " + ex.Message);
                }
            }
            return ch;
        }

        /// <summary>
        /// "Dieser PC" steht fest (Windows beachtet einen eigenen Wert dort nicht). Alles davor
        /// bekommt kleinere, alles danach größere Werte. Frühere Versionen haben ihn überschrieben.
        /// </summary>
        public static void FreeThisPc(Config c)
        {
            var i = c.Find(ThisPc);
            if (i == null || !i.Sort.HasValue) return;
            using (var u = Hkcu()) Restore(u, Classes + ThisPc, SortName, i.OrigSort);
            i.Sort = null;
        }

        /// <summary>Sortierwert unterhalb der angehefteten Ordner. pc = Position von "Dieser PC" in dieser Rubrik.</summary>
        public static int BottomSort(int pos, int pc)
        {
            return pos < pc ? Math.Max(BottomStart, 0x4F - (pc - 1 - pos)) : 0x58 + 2 * (pos - pc - 1);
        }

        public static void ResetAll(Config c, List<string> errors)
        {
            var now = Scan();
            foreach (var i in c.Items)
            {
                try
                {
                    if (i.Kind == Kind.Own) { DeleteOwn(i.Clsid); continue; }
                    if (i.Proxy != null) { DeleteOwn(i.Proxy); DeleteLink(i); }
                    if (i.InPins && !Pins.Set(i.Path, false)) errors.Add(i.Path + ": bitte im Explorer selbst lösen (Rechtsklick)");
                    string clsid = Resolve(i, now);
                    if (clsid == null || !i.HasOrig) continue;
                    using (var u = Hkcu())
                        foreach (var b in i.Kind == Kind.System ? new[] { Classes } : new[] { Classes, ClassesWow })
                        {
                            if (i.Sort.HasValue) Restore(u, b + clsid, SortName, i.OrigSort);
                            if (i.Visible.HasValue || i.Proxy != null) Restore(u, b + clsid, Pinned, i.OrigPinned);
                        }
                    ResetName(i, clsid);
                    ResetIcon(i, clsid);
                }
                catch (Exception ex) { errors.Add((i.Name ?? i.Id) + ": " + ex.Message); }
            }
        }

        public static void ResetName(ItemConfig i, string clsid)
        {
            if (i.Name == null) return;
            if (!string.IsNullOrEmpty(i.OrigName)) WriteName(i, clsid, i.OrigName);
            else if (clsid == ThisPc)
                using (var u = Hkcu()) using (var k = u.OpenSubKey(UserClsid + ThisPc, true))
                    if (k != null) k.DeleteValue("", false);
        }

        public static void ResetIcon(ItemConfig i, string clsid)
        {
            if (i.Icon != null && !string.IsNullOrEmpty(i.OrigIcon)) WriteIcon(i, clsid, i.OrigIcon);
        }

        // ---------- Sonstiges ----------

        /// <summary>"Alle Ordner anzeigen" hebelt die Reihenfolge aus.</summary>
        public static bool ShowAllFolders
        {
            get { using (var u = Hkcu()) return object.Equals(Get(u, Advanced, "NavPaneShowAllFolders"), 1); }
            set { using (var u = Hkcu()) Set(u, Advanced, "NavPaneShowAllFolders", value ? 1 : 0, RegistryValueKind.DWord); }
        }

        /// <summary>
        /// "Nextcloud - cloud.example.org - Max" wird zu "cloud.example.org",
        /// "Fotos - cloud.example.org - Max" zu "cloud.example.org - Fotos". null = passt nicht.
        /// </summary>
        public static string ServerFirst(string name, bool withUser)
        {
            const string host = @"(?<h>(?:[A-Za-z0-9-]+\.)+[A-Za-z0-9-]{2,}(?::\d+)?|localhost(?::\d+)?)";
            var m = Regex.Match(name ?? "", @"^(?<f>.+?) - " + host + @"(?:/\S*)?(?: - (?<u>.+))?$");
            if (!m.Success) m = Regex.Match(name ?? "", @"^(?<f>.+?) - (?<u>[^@]+)@" + host + @"(?:/\S*)?$");
            if (!m.Success) return null;
            string r = m.Groups["h"].Value;
            if (!string.Equals(m.Groups["f"].Value, "Nextcloud", StringComparison.OrdinalIgnoreCase)) r += " - " + m.Groups["f"].Value;
            if (withUser && m.Groups["u"].Success) r += " - " + m.Groups["u"].Value;
            return r;
        }

        public static string Diagnose()
        {
            var sb = new StringBuilder();
            sb.AppendLine("ExplorerShorts " + Program.Version + ", Windows " + Environment.OSVersion.Version);
            using (var m = Hklm()) sb.AppendLine("Build " + Get(m, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild") + "." +
                                                 Get(m, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR"));
            sb.AppendLine("Alle Ordner anzeigen: " + ShowAllFolders);
            foreach (var e in Scan())
                sb.AppendLine(string.Format("0x{0:X} {1} {2} \"{3}\" {4} {5} CloudAPI={6}", e.Sort, e.Visible ? "an " : "aus", e.Kind, e.Name, e.Clsid,
                                            e.Path, SyncRootFor(e.Clsid) != null));
            return sb.ToString();
        }
    }

    /// <summary>Angeheftete Ordner (Schnellzugriff), über die Shell von Windows.</summary>
    public static class Pins
    {
        public static Func<string, bool, bool> Set = SetShell;

        static dynamic Find(dynamic shell, string path)
        {
            dynamic home = shell.NameSpace("shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}");
            if (home == null) return null;
            foreach (dynamic f in home.Items())
                if (string.Equals((string)f.Path, path, StringComparison.OrdinalIgnoreCase) && object.Equals(f.ExtendedProperty("System.Home.IsPinned"), true))
                    return f;
            return null;
        }

        /// <summary>Heftet an oder löst. true erst, wenn Windows den neuen Zustand bestätigt.</summary>
        static bool SetShell(string path, bool on)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic now = Find(shell, path);
                if ((now != null) == on) return true;
                if (on) shell.NameSpace(path).Self.InvokeVerb("pintohome");
                else now.InvokeVerb("unpinfromhome");
                for (int i = 0; i < 25; i++)
                {
                    System.Threading.Thread.Sleep(200);
                    if ((Find(shell, path) != null) == on) return true;
                }
            }
            catch (Exception) { }
            return false;
        }
    }
}
