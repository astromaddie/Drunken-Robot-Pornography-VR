using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

// Run from the extracted release. The game stays in the player's own copy.
class InstallVR
{
    const string Player = "DRP";
    const string Folder = "DRPVR";
    const string AssemblyHash = "27a9085c6c9321005b3ca52389bf1fb6a15e4be32da71f98d3a6db2fe30238f7";

    static void Check(string path, string expected)
    {
        using (var input = File.OpenRead(path))
        using (var sha = SHA256.Create())
        {
            var digest = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            if (digest != expected)
                throw new InvalidDataException("Unsupported " + Path.GetFileName(path) +
                    ". Use the original Windows build from Steam depot 209061.");
        }
    }

    static void CopyTree(string source, string dest)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Use a game folder without links.");
        Directory.CreateDirectory(dest);
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            var target = Path.Combine(dest, Path.GetFileName(entry));
            var attrs = File.GetAttributes(entry);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Unexpected link in game data.");
            if ((attrs & FileAttributes.Directory) != 0) CopyTree(entry, target);
            else File.Copy(entry, target);
        }
    }

    static void Extract(string name, string target)
    {
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var output = File.Create(target)) input.CopyTo(output);
    }

    static void Install(string source, string dest)
    {
        if (Directory.Exists(dest) || File.Exists(dest))
            throw new IOException("Choose a new destination. Nothing will be overwritten.");
        string data = Player + "_Data";
        var managed = Path.Combine(source, data, "Managed");
        var original = Path.Combine(managed, "Assembly-CSharp.dll");
        Check(original, AssemblyHash);
        string prefix = source.TrimEnd(new[] { Path.DirectorySeparatorChar }) + Path.DirectorySeparatorChar;
        if (dest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a destination outside the original game.");
        string parent = Path.GetDirectoryName(dest);
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Missing output folder " + parent);
        var work = Path.Combine(parent, ".vr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            Console.WriteLine("Copying game data...");
            foreach (var file in new[] { Player + ".exe", "steam_api.dll", "controller.vdf" })
                File.Copy(Path.Combine(source, file), Path.Combine(work, file));
            CopyTree(Path.Combine(source, data), Path.Combine(work, data));
            foreach (var file in new[] { "openvr_api.dll", "drp_actions.json", "drp_frame.json" })
                Extract(file, Path.Combine(work, file));
            var plugins = Path.Combine(work, data, "Plugins");
            Directory.CreateDirectory(plugins);
            Extract("DRPBridge.dll", Path.Combine(plugins, "DRPBridge.dll"));
            var output = Path.Combine(work, data, "Managed");
            var helper = Path.Combine(output, "FrameVR.dll");
            Extract("FrameVR.dll", helper);
            Console.WriteLine("Patching the VR copy...");
            var assembly = Path.Combine(output, "Assembly-CSharp.dll");
            File.Delete(assembly);
            Patch.Main(new[] { original, helper, assembly });
            Directory.Move(work, dest);
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
        }
    }

    static int Main(string[] args)
    {
        bool prompt = args.Length == 0;
        try
        {
            if (args.Length > 2) throw new ArgumentException("Expected a game folder and optional new destination.");
            Console.WriteLine(Folder + "  |  Steam Frame");
            if (prompt) Console.WriteLine("Drop the folder containing " + Player + ".exe here and press Enter.");
            var input = (prompt ? Console.ReadLine() : args[0]);
            if (String.IsNullOrWhiteSpace(input)) throw new ArgumentException("No game folder selected.");
            string source = Path.GetFullPath(input.Trim().Trim(new[] { '"' }));
            string dest = Path.GetFullPath(args.Length == 2 ? args[1] :
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Folder));
            Install(source, dest);
            Console.WriteLine("Created " + dest);
            Console.WriteLine("See README.md for the Steam Frame shortcut and launch options.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Install failed. " + error.Message);
            return 1;
        }
        finally
        {
            if (prompt) { Console.WriteLine("Press Enter to close."); Console.ReadLine(); }
        }
    }
}
