using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace LedStudio.Core;

/// <summary>Scelte del filtro per le icone.</summary>
public sealed record IconTintOptions
{
    public bool Enabled { get; init; }
    /// <summary>Null = lo stesso colore di Windows.</summary>
    public string? Color { get; init; }
    public IconTintStyle Style { get; init; }
    public double Amount { get; init; } = 1;
    /// <summary>Cartelle in genere (richiede l'amministratore); quelle con contenuto mostrano comunque l'anteprima gialla.</summary>
    public bool Folders { get; init; } = true;
    /// <summary>Le singole cartelle sul desktop, con un <c>desktop.ini</c> ciascuna.</summary>
    public bool DesktopFolders { get; init; } = true;
    public bool System { get; init; } = true;
    public bool Desktop { get; init; } = true;
    public bool Taskbar { get; init; } = true;
    public bool StartMenu { get; init; } = true;
    /// <summary>Icone delle finestre dei programmi aperti (<see cref="WindowIconTinter"/>).</summary>
    public bool Running { get; init; } = true;
    public bool Documents { get; init; }
}

/// <summary>Risultato di un'applicazione: icone cambiate, non riuscite, autorizzazione negata.</summary>
public sealed record IconResult(int Changed, int Failed, bool AdminDenied);

/// <summary>
/// Ricolora le icone di Windows creando copie .ico: i programmi e i file di sistema non vengono modificati, si cambia
/// solo «quale icona mostrare». Prima di ogni cambio il valore precedente finisce in <c>backup.json</c>.
/// Le cartelle e il desktop comune a tutti gli utenti richiedono l'amministratore: se ne occupa una seconda copia
/// dell'app (<see cref="RunAdmin"/>), che tiene il proprio backup in ProgramData.
/// </summary>
public static class WindowsIcons
{
    public const string AdminArgument = "--icons-admin";
    public const string RestoreArgument = "--restore-icons";

    private const string ShellIcons = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons";
    private const string ClsidKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\CLSID";

    private static string Folder => Path.Combine(AppSettings.Folder, "icons");
    private static string BackupFile => Path.Combine(Folder, "backup.json");
    private static string AdminFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LedStudio", "icons");
    private static string AdminBackupFile => Path.Combine(AdminFolder, "backup.json");
    private static string UserDesktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    private static string CommonDesktop => Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
    private static string UserStart => Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    private static string CommonStart => Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
    private static string TaskbarFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    /// <summary>Icona di un collegamento prima della tinta e percorso che gli abbiamo dato.</summary>
    public sealed record LinkBackup(string Path, string Icon, int Index, string Ours);

    /// <summary>Cartella a cui abbiamo aggiunto un <c>desktop.ini</c> e se aveva già l'attributo di sola lettura.</summary>
    public sealed record FolderBackup(string Path, bool ReadOnly, string Ours);

    public sealed class Backup
    {
        public List<FolderBackup> Folders { get; set; } = new();
        public List<RegistryBackup> Values { get; set; } = new();
        public List<LinkBackup> Links { get; set; } = new();
    }

    public sealed class AdminBackup
    {
        public bool FoldersChanged { get; set; }
        public Dictionary<string, string?> ShellIcons { get; set; } = new();
        public List<LinkBackup> Links { get; set; } = new();
    }

    public sealed class AdminJob
    {
        /// <summary>Icona per le cartelle; null = rimetti quella di Windows.</summary>
        public string? FolderIcon { get; set; }
        public Dictionary<string, string> Links { get; set; } = new();
    }

    // ---------- Cosa si può tingere ----------

    // «Questo PC», cartella dell'utente, Rete, Cestino: valori predefiniti di Windows
    private static readonly (string Clsid, string Name, string Default)[] SystemIcons =
    {
        ("{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "", @"%SystemRoot%\System32\imageres.dll,-109"),
        ("{59031A47-3F72-44A7-89C5-5595FE6B30EE}", "", @"%SystemRoot%\System32\imageres.dll,-123"),
        ("{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", "", @"%SystemRoot%\System32\imageres.dll,-25"),
        ("{645FF040-5081-101B-9F08-00AA002F954E}", "empty", @"%SystemRoot%\System32\imageres.dll,-55"),
        ("{645FF040-5081-101B-9F08-00AA002F954E}", "full", @"%SystemRoot%\System32\imageres.dll,-54"),
        ("{645FF040-5081-101B-9F08-00AA002F954E}", "", @"%SystemRoot%\System32\imageres.dll,-55"),
    };

    private static readonly string[] DocumentTypes =
    {
        ".pdf", ".txt", ".rtf", ".doc", ".docx", ".odt", ".xls", ".xlsx", ".ods", ".csv", ".ppt", ".pptx", ".odp",
        ".zip", ".7z", ".rar", ".htm", ".html", ".xml", ".json", ".mp3", ".wav", ".flac",
    };

    private static IconImage? FolderSource() => IconImage.FromLocation(@"%SystemRoot%\System32\imageres.dll", -3);

    private static (string Path, int Index) ParseLocation(string text)
    {
        int comma = text.LastIndexOf(',');
        return comma > 0 && int.TryParse(text[(comma + 1)..], out int i) ? (text[..comma], i) : (text, 0);
    }

    private static IEnumerable<string> LinksIn(string folder, bool deep = false)
    {
        try
        {
            // .url: giochi Epic e Steam, siti
            return Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = deep, IgnoreInaccessible = true })
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".lnk" or ".url").ToList();
        }
        catch { return Array.Empty<string>(); }
    }

    private static bool IsOurs(string icon) =>
        icon.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) || icon.StartsWith(AdminFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Alcune icone vere, non tinte, per l'anteprima: cartella, Questo PC, Cestino e qualche collegamento.</summary>
    public static Task<List<(string Name, IconImage Icon, bool Taskbar)>> SamplesAsync() => OnSta(() =>
    {
        var list = new List<(string, IconImage, bool)>();
        void Add(string name, IconImage? icon, bool taskbar = false) { if (icon is not null) list.Add((name, icon.Resize(96), taskbar)); }
        Add("Cartella", FolderSource());
        foreach (var (i, name) in new[] { (0, "Questo PC"), (3, "Cestino") })
        {
            var (path, index) = ParseLocation(SystemIcons[i].Default);
            Add(name, IconImage.FromLocation(path, index));
        }
        foreach (var link in LinksIn(UserDesktop).Concat(LinksIn(CommonDesktop)).Take(3)) Add(Path.GetFileNameWithoutExtension(link), LinkSource(link));
        foreach (var link in LinksIn(TaskbarFolder).Take(6)) Add(Path.GetFileNameWithoutExtension(link), LinkSource(link), true);
        return list;
    });

    public static bool HasBackup => File.Exists(BackupFile) || File.Exists(AdminBackupFile);

    // ---------- Applicazione ----------

    public static Task<IconResult> ApplyAsync(IconTintOptions o, Rgb color) => OnSta(() =>
    {
        // si riparte sempre dalle icone originali: cambiare idea non sovrappone le tinte
        var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        RestoreUser(touched);
        Directory.CreateDirectory(Folder);
        string stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff"); // nome nuovo: Windows tiene in memoria le icone per percorso
        int number = 0, changed = 0, failed = 0;
        var backup = new Backup();

        string? Make(Func<IconImage?> source)
        {
            try
            {
                if (source() is not { } icon) { failed++; return null; }
                string file = Path.Combine(Folder, $"{stamp}-{number++}.ico");
                icon.Tint(color, o.Style, o.Amount).SaveIco(file);
                return file;
            }
            catch (Exception ex) { failed++; Log.Write("Icone: " + ex.Message); return null; }
        }

        void SetValue(string key, string name, string ico)
        {
            var old = RegistryBackup.Read(key, name);
            // backup perso: un'icona nostra non è mai «quella di prima»
            backup.Values.Add(old.Value is not null && IsOurs(old.Value) ? old with { Kind = null, Value = null } : old);
            Save(BackupFile, backup); // prima il backup, poi la modifica
            using var k = Registry.CurrentUser.CreateSubKey(key);
            k.SetValue(name, ico + ",0", RegistryValueKind.ExpandString);
            changed++;
        }

        if (o.System)
            foreach (var (clsid, name, fallback) in SystemIcons)
            {
                string key = $@"{ClsidKey}\{clsid}\DefaultIcon";
                string location = RegistryBackup.Read(key, name).Value is { Length: > 0 } v && !IsOurs(v) ? v : fallback;
                var (path, index) = ParseLocation(location);
                if (Make(() => IconImage.FromLocation(path, index)) is { } ico) SetValue(key, name, ico);
            }

        if (o.Documents)
            foreach (var type in DocumentTypes.Select(e => (Id: Association(e, 20), Icon: Association(e, 15)))
                         // le app dello Store usano icone del pacchetto, «%1» è l'icona del file stesso
                         .Where(t => t.Id is not null && t.Icon is not null && !t.Id.StartsWith("AppX") && t.Id != "Unknown" && !t.Icon.Contains('%') && !t.Icon.StartsWith('@'))
                         .DistinctBy(t => t.Id))
            {
                var (path, index) = ParseLocation(type.Icon!);
                if (Make(() => IconImage.FromLocation(path, index)) is { } ico) SetValue($@"Software\Classes\{type.Id}\DefaultIcon", "", ico);
            }

        foreach (var link in (o.Desktop ? LinksIn(UserDesktop) : Array.Empty<string>()).Concat(o.Taskbar ? LinksIn(TaskbarFolder) : Array.Empty<string>())
                     .Concat(o.StartMenu ? LinksIn(UserStart, true) : Array.Empty<string>()))
        {
            if (Make(() => LinkSource(link)) is not { } ico) continue;
            try
            {
                var (icon, index) = GetLinkIcon(link);
                if (IsOurs(icon)) (icon, index) = ("", 0);
                backup.Links.Add(new LinkBackup(link, icon, index, ico));
                Save(BackupFile, backup);
                SetLinkIcon(link, ico, 0);
                touched.Add(link);
                changed++;
            }
            catch (Exception ex) { failed++; Log.Write("Icone: collegamento non modificato: " + ex.Message); }
        }

        if (o.DesktopFolders && Make(FolderSource) is { } folderIcon)
            foreach (var dir in Directory.GetDirectories(UserDesktop))
                try
                {
                    // chi ha già un desktop.ini ha un nome o un'icona scelti da qualcuno: non si tocca
                    if (File.Exists(Path.Combine(dir, "desktop.ini")) || File.GetAttributes(dir).HasFlag(FileAttributes.Hidden)) continue;
                    backup.Folders.Add(new FolderBackup(dir, File.GetAttributes(dir).HasFlag(FileAttributes.ReadOnly), folderIcon));
                    Save(BackupFile, backup);
                    SetFolderIcon(dir, folderIcon);
                    touched.Add(dir);
                    changed++;
                }
                catch (Exception ex) { failed++; Log.Write("Icone: cartella non modificata: " + ex.Message); }

        // parte che richiede l'amministratore: solo se serve
        var job = new AdminJob();
        if (o.Folders && Make(FolderSource) is { } folder) job.FolderIcon = folder;
        foreach (var link in (o.Desktop ? LinksIn(CommonDesktop) : Array.Empty<string>()).Concat(o.StartMenu ? LinksIn(CommonStart, true) : Array.Empty<string>()))
            if (Make(() => LinkSource(link)) is { } ico) job.Links[link] = ico;
        touched.UnionWith(AdminLinks());
        bool denied = false;
        if (job.FolderIcon is not null || job.Links.Count > 0 || File.Exists(AdminBackupFile))
        {
            int count = (job.FolderIcon is null ? 0 : 1) + job.Links.Count;
            switch (Elevate(job))
            {
                case 0: changed += count; break;
                case null: denied = true; break;
                default: failed += Math.Max(1, count); break;
            }
        }
        CleanFolder(Folder, Directory.GetFiles(Folder, stamp + "-*.ico"));
        touched.UnionWith(AdminLinks());
        Refresh(touched);
        return new IconResult(changed, failed, denied);
    });

    /// <summary>Rimette tutte le icone com'erano. False se l'utente nega l'autorizzazione per la parte di sistema.</summary>
    public static Task<bool> RestoreAsync() => OnSta(() =>
    {
        var touched = AdminLinks().ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool ok = !File.Exists(AdminBackupFile) || Elevate(new AdminJob()) == 0;
        RestoreUser(touched);
        CleanFolder(Folder, Array.Empty<string>());
        Refresh(touched);
        return ok;
    });

    /// <param name="touched">Riceve i collegamenti e le cartelle toccati, da segnalare a Windows.</param>
    private static void RestoreUser(HashSet<string> touched)
    {
        if (Load<Backup>(BackupFile) is not { } backup) return;
        foreach (var v in Enumerable.Reverse(backup.Values))
        {
            var now = RegistryBackup.Read(v.Key, v.Name).Value;
            if (now is not null && !IsOurs(now)) continue; // cambiata da altri nel frattempo: non si tocca
            v.Restore();
            if (v.Kind is not null) continue;
            DeleteIfEmpty(v.Key);
            if (v.Key.StartsWith(@"Software\Classes\")) DeleteIfEmpty(Path.GetDirectoryName(v.Key)!); // creata insieme a DefaultIcon
        }
        RestoreLinks(backup.Links);
        touched.UnionWith(backup.Links.Select(l => l.Path));
        foreach (var f in backup.Folders)
            try
            {
                if (!Directory.Exists(f.Path)) continue;
                string ini = Path.Combine(f.Path, "desktop.ini");
                if (File.Exists(ini))
                {
                    if (File.ReadAllText(ini) != FolderIni(f.Ours)) continue; // personalizzata da altri dopo di noi
                    File.SetAttributes(ini, FileAttributes.Normal);
                    File.Delete(ini);
                }
                if (!f.ReadOnly) File.SetAttributes(f.Path, File.GetAttributes(f.Path) & ~FileAttributes.ReadOnly);
                touched.Add(f.Path);
            }
            catch (Exception ex) { Log.Write("Icone: cartella non ripristinata: " + ex.Message); }
        File.Delete(BackupFile);
    }

    private static IEnumerable<string> AdminLinks() => (Load<AdminBackup>(AdminBackupFile)?.Links ?? new()).Select(l => l.Path);

    private static string FolderIni(string icon) => $"[.ShellClassInfo]\r\nIconResource={icon},0\r\n";

    /// <summary>
    /// Icona di una singola cartella, come Proprietà › Personalizza. È l'unico modo che vale anche per le cartelle con
    /// contenuto: per le altre Windows disegna un'anteprima gialla che ignora l'icona predefinita. L'attributo di sola
    /// lettura su una cartella non blocca nulla: dice solo a Esplora risorse di leggere desktop.ini.
    /// </summary>
    private static void SetFolderIcon(string dir, string icon)
    {
        string ini = Path.Combine(dir, "desktop.ini");
        File.WriteAllText(ini, FolderIni(icon), Encoding.Unicode);
        File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(dir, File.GetAttributes(dir) | FileAttributes.ReadOnly);
    }

    private static void DeleteIfEmpty(string key)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(key))
            if (k is null || k.ValueCount > 0 || k.SubKeyCount > 0) return;
        Registry.CurrentUser.DeleteSubKey(key, false);
    }

    private static void RestoreLinks(IEnumerable<LinkBackup> links)
    {
        foreach (var l in links)
            try
            {
                if (File.Exists(l.Path) && string.Equals(GetLinkIcon(l.Path).Icon, l.Ours, StringComparison.OrdinalIgnoreCase)) SetLinkIcon(l.Path, l.Icon, l.Index);
            }
            catch (Exception ex) { Log.Write("Icone: collegamento non ripristinato: " + ex.Message); }
    }

    /// <summary>
    /// Avvisa Windows che le icone sono cambiate. Quello generico non basta: la barra delle applicazioni e il desktop
    /// tengono in memoria l'icona di ogni elemento finché non arriva un avviso proprio per quel percorso.
    /// </summary>
    private static void Refresh(IEnumerable<string> paths)
    {
        SHChangeNotify(0x08000000, 0x1000, 0, 0); // SHCNE_ASSOCCHANGED, FLUSH
        SHChangeNotify(0x00008000, 0x1003, 0, -1); // SHCNE_UPDATEIMAGE, tutte le immagini
        foreach (var path in paths) NotifyItem(path);
    }

    private static void NotifyItem(string path)
    {
        nint text = Marshal.StringToHGlobalUni(path);
        SHChangeNotify(0x00002000, 0x1005, text, 0); // SHCNE_UPDATEITEM, percorso Unicode
        Marshal.FreeHGlobal(text);
    }

    /// <summary>
    /// Fa rileggere a Windows le icone già tinte, senza riavviare nulla. Per la barra delle applicazioni gli avvisi non
    /// bastano: rilegge un programma fissato solo se la sua icona cambia davvero, quindi si passa per un attimo
    /// dall'originale.
    /// </summary>
    public static Task RefreshAsync() => OnSta(() =>
    {
        if (Load<Backup>(BackupFile) is not { } backup) return false;
        var pins = backup.Links.Where(l => l.Path.StartsWith(TaskbarFolder, StringComparison.OrdinalIgnoreCase) && File.Exists(l.Path)
                                           && string.Equals(GetLinkIcon(l.Path).Icon, l.Ours, StringComparison.OrdinalIgnoreCase)).ToList();
        try
        {
            foreach (var l in pins) { SetLinkIcon(l.Path, l.Icon, l.Index); NotifyItem(l.Path); }
            if (pins.Count > 0) Thread.Sleep(250);
        }
        finally
        {
            foreach (var l in pins)
                try { SetLinkIcon(l.Path, l.Ours, 0); }
                catch (Exception ex) { Log.Write("Icone: collegamento non aggiornato: " + ex.Message); }
        }
        Refresh(backup.Links.Select(l => l.Path).Concat(backup.Folders.Select(f => f.Path)).Concat(AdminLinks()));
        return true;
    });

    // ---------- Parte da amministratore ----------

    /// <summary>Esegue il lavoro con autorizzazione. Null = negata dall'utente, 0 = riuscito.</summary>
    private static int? Elevate(AdminJob job)
    {
        Directory.CreateDirectory(Folder);
        string file = Path.Combine(Folder, "admin.json");
        Save(file, job);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{AdminArgument} \"{file}\"") { UseShellExecute = true, Verb = "runas" });
            p!.WaitForExit();
            return p.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return null; } // ERROR_CANCELLED
        finally { File.Delete(file); }
    }

    /// <summary>
    /// Punto d'ingresso della copia con diritti di amministratore. Accetta solo icone .ico valide e collegamenti
    /// del desktop comune; le icone vengono copiate in ProgramData perché valgono per tutti gli utenti.
    /// </summary>
    public static int RunAdmin(string jobFile)
    {
        try
        {
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) return 5;
            if (Load<AdminJob>(jobFile) is not { } job) return 2;
            return OnSta(() => { ApplyAdmin(job); return 0; }).GetAwaiter().GetResult();
        }
        catch (Exception ex) { Log.Write("Icone (amministratore): " + ex); return 1; }
    }

    private static void ApplyAdmin(AdminJob job)
    {
        var backup = Load<AdminBackup>(AdminBackupFile) ?? new AdminBackup();
        RestoreLinks(backup.Links);
        backup.Links.Clear();
        Directory.CreateDirectory(AdminFolder);
        string stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
        int number = 0;
        string Import(string source)
        {
            var bytes = File.ReadAllBytes(source);
            if (bytes.Length is < 22 or > 2_000_000 || BitConverter.ToInt32(bytes, 0) != 0x00010000) throw new InvalidDataException("icona non valida");
            string file = Path.Combine(AdminFolder, $"{stamp}-{number++}.ico");
            File.WriteAllBytes(file, bytes);
            return file;
        }

        using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        {
            if (job.FolderIcon is not null)
            {
                string ico = Import(job.FolderIcon);
                using var k = hklm.CreateSubKey(ShellIcons);
                if (!backup.FoldersChanged)
                {
                    foreach (var n in new[] { "3", "4" }) backup.ShellIcons[n] = k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    backup.FoldersChanged = true;
                    Save(AdminBackupFile, backup);
                }
                foreach (var n in new[] { "3", "4" }) k.SetValue(n, ico + ",0", RegistryValueKind.ExpandString); // chiusa e aperta
            }
            else if (backup.FoldersChanged)
            {
                using (var k = hklm.CreateSubKey(ShellIcons))
                    foreach (var (n, v) in backup.ShellIcons)
                        if (v is null) k.DeleteValue(n, false); else k.SetValue(n, v, RegistryValueKind.ExpandString);
                backup.FoldersChanged = false;
                backup.ShellIcons.Clear();
                using var check = hklm.OpenSubKey(ShellIcons);
                if (check is { ValueCount: 0, SubKeyCount: 0 }) { check.Close(); hklm.DeleteSubKey(ShellIcons, false); }
            }
        }

        foreach (var (link, source) in job.Links)
        {
            string full = Path.GetFullPath(link);
            if (!new[] { CommonDesktop, CommonStart }.Any(d => full.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                || Path.GetExtension(full).ToLowerInvariant() is not (".lnk" or ".url")) continue;
            try
            {
                string ico = Import(source);
                var (icon, index) = GetLinkIcon(full);
                if (IsOurs(icon)) (icon, index) = ("", 0);
                backup.Links.Add(new LinkBackup(full, icon, index, ico));
                Save(AdminBackupFile, backup);
                SetLinkIcon(full, ico, 0);
            }
            catch (Exception ex) { Log.Write("Icone: collegamento non modificato: " + ex.Message); } // uno solo non ferma gli altri
        }

        if (backup.FoldersChanged || backup.Links.Count > 0) CleanFolder(AdminFolder, Directory.EnumerateFiles(AdminFolder, stamp + "-*.ico"));
        else
        {
            CleanFolder(AdminFolder, Array.Empty<string>());
            File.Delete(AdminBackupFile);
        }
    }

    // ---------- Collegamenti ----------

    /// <summary>Icona originale di un collegamento, anche se in questo momento è tinto (desktop comune).</summary>
    private static IconImage? LinkSource(string link)
    {
        var (icon, index) = GetLinkIcon(link);
        if (IsOurs(icon))
        {
            var known = (Load<Backup>(BackupFile)?.Links ?? new()).Concat(Load<AdminBackup>(AdminBackupFile)?.Links ?? new())
                .FirstOrDefault(l => string.Equals(l.Path, link, StringComparison.OrdinalIgnoreCase));
            (icon, index) = known is null ? ("", 0) : (known.Icon, known.Index);
        }
        if (icon.Length > 0 && IconImage.FromLocation(icon, index) is { } own) return own;
        string target = IsUrl(link) ? "" : GetLinkTarget(link);
        if (target.Length > 0 && (File.Exists(target) || Directory.Exists(target))) return IconImage.FromProgram(target);
        return IconImage.FromShellItem(link); // app dello Store: la destinazione non è un file
    }

    private static T WithLink<T>(string path, bool write, Func<IShellLinkW, T> action)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(path, write ? 2 : 0); // STGM_READWRITE / STGM_READ
            var result = action(link);
            if (write) ((IPersistFile)link).Save(path, true);
            return result;
        }
        finally { Marshal.ReleaseComObject(link); }
    }

    private static bool IsUrl(string path) => path.EndsWith(".url", StringComparison.OrdinalIgnoreCase);

    private static (string Icon, int Index) GetLinkIcon(string path)
    {
        if (!IsUrl(path))
            return WithLink(path, false, l =>
            {
                var text = new StringBuilder(1024);
                l.GetIconLocation(text, text.Capacity, out int index);
                return (text.ToString(), index);
            });
        var file = new StringBuilder(1024);
        GetPrivateProfileString("InternetShortcut", "IconFile", "", file, file.Capacity, path);
        return (file.ToString(), (int)GetPrivateProfileInt("InternetShortcut", "IconIndex", 0, path));
    }

    private static string GetLinkTarget(string path) => WithLink(path, false, l =>
    {
        var text = new StringBuilder(1024);
        return l.GetPath(text, text.Capacity, 0, 0) == 0 ? Environment.ExpandEnvironmentVariables(text.ToString()) : "";
    });

    private static void SetLinkIcon(string path, string icon, int index)
    {
        if (!IsUrl(path)) { WithLink(path, true, l => { l.SetIconLocation(icon, index); return true; }); return; }
        bool none = icon.Length == 0; // null toglie la riga
        if (!WritePrivateProfileString("InternetShortcut", "IconFile", none ? null : icon, path)
            || !WritePrivateProfileString("InternetShortcut", "IconIndex", none ? null : index.ToString(), path)) throw new Win32Exception();
    }

    // ---------- Utilità ----------

    private static readonly object Gate = new();

    /// <summary>La shell vuole un thread STA.</summary>
    private static Task<T> OnSta<T>(Func<T> action)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            // una alla volta: l'aggiornamento periodico non deve incrociare un'applicazione o un ripristino
            try { lock (Gate) done.SetResult(action()); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true, Name = "Icone" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static string? Association(string extension, int what)
    {
        var text = new StringBuilder(1024);
        uint size = (uint)text.Capacity;
        return AssocQueryString(0, what, extension, null, text, ref size) == 0 && text.Length > 0 ? text.ToString() : null;
    }

    private static void CleanFolder(string folder, IEnumerable<string> keep)
    {
        if (!Directory.Exists(folder)) return;
        var used = keep.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(folder, "*.ico"))
            if (!used.Contains(f)) try { File.Delete(f); } catch { /* in uso: al prossimo giro */ }
    }

    private static T? Load<T>(string file) where T : class
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file)) : null; }
        catch (Exception ex) { Log.Write($"Icone: {Path.GetFileName(file)} non leggibile: {ex.Message}"); return null; }
    }

    private static void Save<T>(string file, T value)
    {
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(file + ".tmp", file, true);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, nint findData, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetPrivateProfileString(string section, string key, string fallback, [Out] StringBuilder text, int size, string file);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetPrivateProfileInt(string section, string key, int fallback, string file);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WritePrivateProfileString(string section, string key, string? value, string file);
    [DllImport("shell32.dll")] private static extern void SHChangeNotify(int what, uint flags, nint item1, nint item2);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, EntryPoint = "AssocQueryStringW")]
    private static extern int AssocQueryString(int flags, int what, string association, string? extra, [Out] StringBuilder text, ref uint size);
}
