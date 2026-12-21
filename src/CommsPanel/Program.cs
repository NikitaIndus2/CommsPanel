namespace CommsPanel;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--self-test") {
            try { File.WriteAllText(args[1], SelfTests.RunAsync().GetAwaiter().GetResult()); }
            catch (Exception e) { File.WriteAllText(args[1], "FAIL: " + e); Environment.ExitCode = 1; }
            return;
        }
        bool dialogTest = args.Length >= 2 && args[0] == "--dialog-test";
        string? report = args.Length >= 2 && (args[0] == "--ui-smoke" || dialogTest) ? Path.GetFullPath(args[1]) : null;
        if (report is not null) LocalSettings.UseTestRoot(Path.Combine(Path.GetDirectoryName(report)!, "smoke-profile"));
        using var mutex = new Mutex(true, "Local\\CommsPanel-8A19A89C", out bool first);
        if (!first && report is null) { MessageBox.Show("Панель уже запущена. Нажми Ctrl + Alt + Space или открой значок в трее.", "Панель связи"); return; }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(report, dialogTest));
    }
}
