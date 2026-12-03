// Originated at BurgessServer. Starts Windows PowerShell without allocating a console.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;

internal static class SilentPowerShellLauncher
{
    // Windows command-line quoting, including embedded quotes and trailing backslashes.
    private static string Quote(string argument)
    {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char character in argument)
        {
            if (character == '\\') { slashes++; continue; }
            if (character == '"')
            {
                result.Append('\\', slashes * 2 + 1).Append('"');
                slashes = 0;
                continue;
            }
            result.Append('\\', slashes).Append(character);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }

    private static int Main(string[] args)
    {
        if (args.Length == 0) return 125;
        try
        {
            var arguments = new StringBuilder();
            foreach (string argument in args)
            {
                if (arguments.Length > 0) arguments.Append(' ');
                arguments.Append(Quote(argument));
            }
            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory,
                    @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = arguments.ToString(),
                WorkingDirectory = Environment.CurrentDirectory,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (var process = Process.Start(start))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }
        catch (Exception error)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "silent-launcher-errors.log"), DateTimeOffset.Now.ToString("o") +
                    " " + error.Message + Environment.NewLine);
            }
            catch { }
            return 125;
        }
    }
}
