using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using YerelDisk;

// Claude 1.31.0 (language branch): the appearance preference file follows the ScanProfiles safety line against links, placeholders and ACLs.
internal static class Tests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }

    static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        string fixtures = Path.Combine(output, "own-fixtures"); Directory.CreateDirectory(fixtures);
        try
        {
            string outside = Path.Combine(fixtures, "outside"); Directory.CreateDirectory(outside);
            string store = Path.Combine(outside, "ayarlar.json");
            var own = AppearancePreferences.Load(store); own.SetLanguage("en");
            Check(File.Exists(store) && AppearancePreferences.Load(store).Language == "en", "The own preference file is written and read through the explicit local path");
            byte[] original = File.ReadAllBytes(store);

            // Parent junction: nothing is read, written or deleted through it.
            string junction = Path.Combine(fixtures, "linked-parent");
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("-NoProfile"); start.ArgumentList.Add("-NonInteractive"); start.ArgumentList.Add("-Command");
            start.ArgumentList.Add("$ErrorActionPreference='Stop';New-Item -ItemType Junction -Path '" + junction.Replace("'", "''") + "' -Target '" + outside.Replace("'", "''") + "' | Out-Null");
            using (var process = Process.Start(start)!) { string error = process.StandardError.ReadToEnd(); process.StandardOutput.ReadToEnd(); process.WaitForExit(); if (process.ExitCode != 0) throw new Exception(error); }
            var linked = AppearancePreferences.Load(Path.Combine(junction, "ayarlar.json"));
            Check(linked.Language == null && !linked.Dark, "A parent junction is rejected before the linked payload is read");
            linked.SetDark(true);
            Check(linked.Dark && linked.LastWriteFailed && File.ReadAllBytes(store).SequenceEqual(original), "A save cannot replace a payload reached through a parent junction");
            linked.Reset();
            Check(File.Exists(store) && File.ReadAllBytes(store).SequenceEqual(original), "A reset cannot delete a payload reached through a parent junction");
            var directoryPayload = AppearancePreferences.Load(junction);
            directoryPayload.SetDark(true); directoryPayload.Reset();
            Check(Directory.Exists(junction) && File.ReadAllBytes(store).SequenceEqual(original), "A junction or folder cannot masquerade as the preference file");

            // Cloud / offline placeholder: neither replaced nor deleted.
            string cloud = Path.Combine(outside, "cloud-ayarlar.json"); File.WriteAllText(cloud, "{bad");
            File.SetAttributes(cloud, FileAttributes.Normal | FileAttributes.Offline);
            try
            {
                var placeholder = AppearancePreferences.Load(cloud);
                Check(placeholder.Language == null && !placeholder.Dark, "A cloud / offline placeholder is not read");
                placeholder.SetDark(true); placeholder.Reset();
                File.SetAttributes(cloud, FileAttributes.Normal);
                Check(File.ReadAllText(cloud) == "{bad", "A cloud / offline placeholder is neither replaced nor deleted");
            }
            finally { File.SetAttributes(cloud, FileAttributes.Normal); }

            // Read-data ACL denial: defaults, no fallback read, no replacement.
            var file = new FileInfo(store); string acl = file.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            try
            {
                var denied = file.GetAccessControl(); denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny)); file.SetAccessControl(denied);
                var locked = AppearancePreferences.Load(store);
                Check(locked.Language == null && !locked.Dark, "A read-denied file gives the defaults without a fallback read");
            }
            finally { var restore = new FileSecurity(); restore.SetSecurityDescriptorSddlForm(acl, AccessControlSections.Access); file.SetAccessControl(restore); }
            Check(AppearancePreferences.Load(store).Language == "en" && File.ReadAllBytes(store).SequenceEqual(original), "Restoring the permissions restores access with unchanged contents");

            log.Add($"ALL CHECKS PASSED ({log.Count})"); return 0;
        }
        catch (Exception ex) { log.Add("FAIL " + ex); return 1; }
        finally { File.WriteAllLines(Path.Combine(output, "results.txt"), log); foreach (string line in log) Console.WriteLine(line); }
    }
}
