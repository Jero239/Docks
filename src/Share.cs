using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Un dossier partagé avec un autre PC de la maison. Il a son propre compte Windows, qui ne sert qu'à lui : le mot de passe de l'utilisateur ne quitte jamais ce PC.</summary>
    static class Share
    {
        const string Name = "Docks"; public const string User = "docks-partage", On_ = "--partage", Off_ = "--partage-fin";
        static Settings S => Settings.Current; static FileSystemWatcher watch;
        public static string Host => Environment.MachineName;
        public static string Address => "smb://" + Host + ".local/" + Name;
        /// <summary>Le dossier que Windows partage en ce moment, ou null.</summary>
        public static string Folder
        {
            get
            {
                try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\LanmanServer\Shares")) return (k?.GetValue(Name) as string[])?.FirstOrDefault(l => l.StartsWith("Path=", StringComparison.OrdinalIgnoreCase))?.Substring(5); }
                catch (Exception e) { Log.Write("Dossier partagé", e); return null; }
            }
        }
        public static string Usual => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Partage");
        /// <summary>Le mot de passe de ce compte, tiré au hasard et enregistré chiffré ; null s'il vient d'un autre PC.</summary>
        public static string Key { get { try { return S.ShareKey == null ? null : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(S.ShareKey), null, DataProtectionScope.CurrentUser)); } catch (Exception e) when (e is CryptographicException || e is FormatException) { return null; } } }
        static string NewKey()
        {
            const string set = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // rien qui se confonde
            using (var r = RandomNumberGenerator.Create()) while (true)
                {
                    var b = new byte[64]; r.GetBytes(b); var k = new string(b.Where(x => x < 256 / set.Length * set.Length).Take(20).Select(x => set[x % set.Length]).ToArray()); if (k.Length < 20 || !k.Any(char.IsUpper) || !k.Any(char.IsLower) || !k.Any(char.IsDigit)) continue;
                    S.ShareKey = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(k), null, DataProtectionScope.CurrentUser)); Settings.Save(); return k;
                }
        }
        /// <summary>Partager tout un disque, Windows ou tout le profil serait dangereux.</summary>
        public static bool Fine(string dir)
        {
            var d = Path.GetFullPath(dir).TrimEnd('\\'); if (d.Length < 4 || d.StartsWith(@"\\")) return false;
            bool Within(string a, string b) => b != "" && (a + "\\").StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); string Of(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
            return !Within(d, Of(Environment.SpecialFolder.Windows)) && !Within(d, Of(Environment.SpecialFolder.ProgramFiles)) && !Within(d, Of(Environment.SpecialFolder.ProgramFilesX86)) && !Within(d, Of(Environment.SpecialFolder.CommonApplicationData)) && !Within(Of(Environment.SpecialFolder.ApplicationData), d) && !Within(d, Path.GetDirectoryName(Of(Environment.SpecialFolder.ApplicationData)));
        }

        // ---- Demander à Windows : à faire hors de l'affichage, la question d'administrateur peut rester longtemps
        public static bool Start(string dir)
        {
            try { Directory.CreateDirectory(dir); return Ask(On_ + " " + Convert.ToBase64String(Encoding.UTF8.GetBytes(dir + "\n" + (Key ?? NewKey())))) && Folder != null; }
            catch (Exception e) { Log.Write("Dossier partagé", e); return false; }
        }
        public static bool Stop() => Ask(Off_) && Folder == null;
        /// <summary>L'utilisateur a répondu « Non » à Windows : inutile de lui dire que ça n'a pas marché.</summary>
        public static bool Refused { get; private set; }
        static bool Ask(string args)
        {
            Refused = false; try { using (var p = Process.Start(new ProcessStartInfo(typeof(App).Assembly.Location, args) { UseShellExecute = true, Verb = "runas" })) return p.WaitForExit(60000) && p.ExitCode == 0; }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { Refused = true; return false; }
        }

        /// <summary>Le côté administrateur : un court passage de Docks.exe, qui ne fait que ça. Rend 0 si tout est en place.</summary>
        public static int Admin(string[] args)
        {
            try
            {
                int i = Array.IndexOf(args, On_); var it = i < 0 ? null : Encoding.UTF8.GetString(Convert.FromBase64String(args[i + 1])).Split('\n'); if (it != null && !Fine(it[0])) return 2;
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(it == null ? Undo : Do))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                start.EnvironmentVariables.Remove("PSModulePath"); // hérité d'un autre PowerShell, il empêcherait de charger les commandes de Windows
                if (it != null) { start.EnvironmentVariables["DOCKS_DOSSIER"] = it[0]; start.EnvironmentVariables["DOCKS_CLE"] = it[1]; }
                using (var p = Process.Start(start)) { var said = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); if (p.ExitCode != 0) Log.Write("Dossier partagé refusé : " + said); return p.ExitCode; }
            }
            catch (Exception e) { Log.Write("Dossier partagé", e); return 1; }
        }
        const string Hide = @"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList";
        // Le compte n'est d'aucun groupe : il ne peut pas ouvrir de session. Le pare-feu ne laisse passer que le réseau de la maison.
        const string Do = @"$ErrorActionPreference = 'Stop'; $u = '" + User + @"'; $d = $env:DOCKS_DOSSIER
try {
  $k = ConvertTo-SecureString $env:DOCKS_CLE -AsPlainText -Force
  if (Get-LocalUser $u -ErrorAction SilentlyContinue) { Set-LocalUser $u -Password $k; Enable-LocalUser $u }
  else { New-LocalUser $u -Password $k -PasswordNeverExpires -UserMayNotChangePassword -AccountNeverExpires -FullName 'Dossier partagé' -Description 'Dossier partagé par Docks' | Out-Null }
  if (-not (Test-Path '" + Hide + @"')) { New-Item '" + Hide + @"' -Force | Out-Null }; New-ItemProperty '" + Hide + @"' $u -Value 0 -PropertyType DWord -Force | Out-Null
  Set-Service LanmanServer -StartupType Automatic; Start-Service LanmanServer
  $old = Get-SmbShare Docks -ErrorAction SilentlyContinue; if ($old) { Remove-SmbShare Docks -Force; if ($old.Path -ne $d) { icacls $old.Path /remove $u | Out-Null } }
  icacls $d /grant ""${u}:(OI)(CI)M"" | Out-Null
  New-SmbShare Docks -Path $d -ChangeAccess ""$env:COMPUTERNAME\$u"" | Out-Null
  Remove-NetFirewallRule -Name Docks-Partage -ErrorAction SilentlyContinue
  New-NetFirewallRule -Name Docks-Partage -DisplayName 'Docks : dossier partagé' -Direction Inbound -Protocol TCP -LocalPort 445 -Profile Private -RemoteAddress LocalSubnet -Action Allow | Out-Null
} catch { ""$_ $($_.InvocationInfo.PositionMessage)""; exit 1 }";
        const string Undo = @"$ErrorActionPreference = 'Stop'; $u = '" + User + @"'
try {
  $old = Get-SmbShare Docks -ErrorAction SilentlyContinue; if ($old) { Remove-SmbShare Docks -Force; icacls $old.Path /remove $u | Out-Null }
  Remove-NetFirewallRule -Name Docks-Partage -ErrorAction SilentlyContinue
  if (Get-LocalUser $u -ErrorAction SilentlyContinue) { Remove-LocalUser $u }
  Remove-ItemProperty '" + Hide + @"' $u -ErrorAction SilentlyContinue
} catch { ""$_ $($_.InvocationInfo.PositionMessage)""; exit 1 }";

        // ---- Un fichier déplacé depuis un autre dossier garde ses anciens droits : sans ceci, l'autre PC ne pourrait pas l'ouvrir
        public static void Watch()
        {
            watch?.Dispose(); watch = null; var dir = Folder; if (dir == null || !Directory.Exists(dir)) return;
            try
            {
                watch = new FileSystemWatcher(dir) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName }; watch.Created += (s, e) => { Open(e.FullPath); Arrived(e.FullPath); }; watch.Renamed += (s, e) => Open(e.FullPath); watch.EnableRaisingEvents = true;
                foreach (var f in Directory.EnumerateFileSystemEntries(dir)) Open(f);
            }
            catch (Exception e) { Log.Write("Dossier partagé", e); }
        }
        /// <summary>Un fichier posé par l'autre PC : l'île le montre une fois qu'il est entier.</summary>
        static async void Arrived(string path)
        {
            try
            {
                if (Path.GetFileName(path).StartsWith(".") || !File.Exists(path) || !(File.GetAccessControl(path, AccessControlSections.Owner).GetOwner(typeof(NTAccount)) is NTAccount who) || !who.Value.EndsWith("\\" + User, StringComparison.OrdinalIgnoreCase)) return;
                long size = -1; for (int i = 0; i < 1800; i++) { await Task.Delay(1000); var f = new FileInfo(path); if (!f.Exists) return; if (f.Length == size) break; size = f.Length; }
                _ = Application.Current?.Dispatcher.BeginInvoke(new Action(() => Island.Got(path, "Dossier partagé", 1)));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is IdentityNotMappedException) { }
            catch (Exception e) { Log.Write("Fichier de l'autre PC", e); }
        }
        static void Open(string path)
        {
            try
            {
                if (!(new NTAccount(Host, User).Translate(typeof(SecurityIdentifier)) is SecurityIdentifier who)) return; bool folder = Directory.Exists(path); if (!folder && !File.Exists(path)) return;
                FileSystemSecurity s = folder ? Directory.GetAccessControl(path, AccessControlSections.Access) : (FileSystemSecurity)File.GetAccessControl(path, AccessControlSections.Access);
                if (s.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<AuthorizationRule>().Any(r => r.IdentityReference == who)) return;
                s.SetAccessRuleProtection(false, false); if (folder) Directory.SetAccessControl(path, (DirectorySecurity)s); else File.SetAccessControl(path, (FileSecurity)s); // reprend les droits du dossier
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is IdentityNotMappedException) { } // déjà reparti, ou à un autre utilisateur
            catch (Exception e) { Log.Write("Dossier partagé", e); }
        }

        // ---- Pour l'autre PC
        public static string Ip => NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(n => n.GetIPProperties()).Where(p => p.GatewayAddresses.Any(g => g.Address.ToString() != "0.0.0.0")).SelectMany(p => p.UnicastAddresses).FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
        /// <summary>Le fichier à lancer une fois sur le PC Linux. Il contient le mot de passe du partage.</summary>
        public static string ForLinux(string to)
        {
            string Read(string name) { using (var r = new StreamReader(typeof(Share).Assembly.GetManifestResourceStream(name), Encoding.UTF8)) return r.ReadToEnd().Replace("\r\n", "\n"); }
            var path = Path.Combine(to, "partage-linux.sh"); File.WriteAllText(path, Read("partage-linux.sh").Replace("@APPLI@", Read("partage-linux.py").TrimEnd()).Replace("@PC@", Host).Replace("@IP@", Ip ?? Host).Replace("@CLE@", Key), new UTF8Encoding(false)); return path;
        }
        /// <summary>Vrai si Windows prend ce réseau pour celui d'un café : son pare-feu y bloque le partage.</summary>
        public static bool Public
        {
            get
            {
                try { dynamic all = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"))); bool any = false; foreach (dynamic n in all.GetNetworks(1)) { if ((int)n.GetCategory() != 0) return false; any = true; } return any; }
                catch (Exception e) { Log.Write("Type de réseau", e); return false; }
            }
        }
    }

    partial class Prefs
    {
        UIElement Shared()
        {
            var dir = Share.Folder; bool on = dir != null, busy = false;
            async void Do(Func<bool> what)
            {
                if (busy) return; busy = true; bool ok = await Task.Run(what); if (ok) await Task.Run((Action)Share.Watch); else if (!Share.Refused) dock.Notify(() => Toast.Badge("\uE783", "Red"), "Partage impossible", "Windows a refusé le réglage", keep: false); busy = false; Again("share");
            }
            void Pick()
            {
                using (var d = new WinForms.FolderBrowserDialog { SelectedPath = dir, ShowNewFolderButton = true })
                {
                    if (d.ShowDialog() != WinForms.DialogResult.OK || d.SelectedPath == dir) return; var to = d.SelectedPath;
                    if (!Share.Fine(to)) { dock.Notify(() => Toast.Badge("\uE783", "Red"), "Ce dossier ne peut pas être partagé", "Choisis-en un plus petit", keep: false); return; } Do(() => Share.Start(to));
                }
            }
            void Linux()
            {
                try { var f = Share.ForLinux(DockWindow.Downloads); dock.Notify(() => Toast.Badge("\uE73E", "Green"), "Fichier pour Linux prêt", System.IO.Path.GetFileName(f), () => Explorer.Show(f), keep: false); }
                catch (Exception e) { Log.Write("Fichier pour Linux", e); dock.Notify(() => Toast.Badge("\uE783", "Red"), "Fichier non enregistré", e.Message, keep: false); }
            }
            var main = Group(null, Toggle("Dossier partagé", on, v => Do(v ? () => Share.Start(Share.Usual) : (Func<bool>)Share.Stop)), !on ? null : Way("\uE8B7", "Dossier", Pick, Tail(dir)), !on ? null : Way("\uE838", "Ouvrir le dossier", () => Shell.Open(dir), Arrow()));
            if (!on || Share.Key == null) return main;
            return Ui.Stack(main, !Share.Public ? null : Group(null, Way("\uE7BA", "Réseau « Public » : le partage est bloqué", () => Shell.Open("ms-settings:network-status"), Tail("Passer en « Privé »"))),
                Group("Sur l'autre PC", Way("\uE756", "Fichier pour Linux", Linux, Arrow()), Copied("\uE71B", "Adresse", Share.Address, Share.Address), Copied("\uE77B", "Nom", Share.User, Share.User), Copied("\uE72E", "Mot de passe", "••••••••", Share.Key)));
        }
        /// <summary>Une ligne qu'un clic copie.</summary>
        static UIElement Copied(string glyph, string name, string shown, string value)
        {
            var t = Ui.Text(shown, 13, false, "Fg2"); int n = 0;
            return Way(glyph, name, async () =>
            {
                var d = new DataObject(); d.SetData(DataFormats.UnicodeText, value); if (value != shown) d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4])); // un mot de passe ne va pas dans l'historique
                try { Clipboard.SetDataObject(d, true); } catch (System.Runtime.InteropServices.ExternalException e) { Log.Write("Copier", e); return; }
                int me = ++n; t.Text = "Copié"; await Task.Delay(1500); if (me == n) t.Text = shown;
            }, t);
        }
    }
}
