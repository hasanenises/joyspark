using System;
using System.IO;
using System.Diagnostics;
internal static class SetupSecurityTests {
    static int Main() {
        if (!JoySparkSetup.StartWithWindowsByDefault(null,false)) return 6;
        if (JoySparkSetup.StartWithWindowsByDefault(null,true)) return 7;
        if (JoySparkSetup.StartWithWindowsByDefault(false,false)) return 8;
        if (!JoySparkSetup.StartWithWindowsByDefault(true,false)) return 9;
        if (JoySparkSetup.StartWithWindowsByDefault(true,true)) return 10;
        if (!JoySparkSetup.WindowsDisabled(new byte[]{3})||!JoySparkSetup.WindowsDisabled(new byte[]{7})||JoySparkSetup.WindowsDisabled(new byte[]{2})||JoySparkSetup.WindowsDisabled(null)) return 11;
        Console.WriteLine("Setup startup default and upgrade opt-out preservation passed.");
        string root = Path.Combine(Path.GetTempPath(), "JoySparkSecurityTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string junction = Path.Combine(root,"junction");
        try {
            string normal = Path.Combine(root,"normal");
            Directory.CreateDirectory(normal);
            string source = Path.Combine(normal,"source.txt");
            string target = Path.Combine(normal,"copy.txt");
            File.WriteAllText(source,"Security test fixture");
            JoySparkSetup.VerifiedCopy(source,target,false);
            if (JoySparkSetup.HashFile(source) != JoySparkSetup.HashFile(target)) return 1;
            File.WriteAllText(source,"Updated fixture");
            JoySparkSetup.VerifiedCopy(source,target,true);
            if (File.ReadAllText(target) != "Updated fixture") return 2;
            string outside = Path.Combine(root,"outside");
            Directory.CreateDirectory(outside);
            string marker = Path.Combine(outside,"marker.txt");
            File.WriteAllText(marker,"unchanged");
            // Junction is deliberately restricted to disposable test folders.
            var start = new ProcessStartInfo("cmd.exe", "/d /c mklink /J \"" + junction + "\" \"" + outside + "\"") {
                UseShellExecute=false, CreateNoWindow=true
            };
            using(var p=Process.Start(start)) { p.WaitForExit(); if(p.ExitCode!=0) return 3; }
            try {
                JoySparkSetup.VerifiedCopy(source,Path.Combine(junction,"marker.txt"),true);
                return 4;
            } catch(IOException) {}
            if(File.ReadAllText(marker)!="unchanged") return 5;
            Console.WriteLine("Setup copy integrity and junction protection passed.");
            return 0;
        } finally {
            if(Directory.Exists(junction)) Directory.Delete(junction,false);
            Directory.Delete(root,true);
        }
    }
}
