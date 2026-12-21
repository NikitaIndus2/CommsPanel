using System.Diagnostics;
using System.Security.Cryptography;

namespace CommsPanel;

internal static class RuntimeInstaller
{
    private static bool installing;
    private const string ExpectedSha256 = "AA0D34BC63AE42C4F6164C2EE6ECFDF573004A2D073234EF23394A8D8ADA2577";

    public static async Task<bool> InstallAsync(IWin32Window? owner)
    {
        if (installing) return false;
        if (MessageBox.Show(owner, "Установить Microsoft Edge WebView2 Runtime? Установщику потребуется интернет.",
            "WebView2", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        installing = true;
        string dir = Path.Combine(LocalSettings.Root, "Setup-" + Guid.NewGuid().ToString("N"));
        string exe = Path.Combine(dir, "WebView2Setup.exe");
        try {
            using var resource = typeof(RuntimeInstaller).Assembly.GetManifestResourceStream("CommsPanel.WebView2Bootstrapper.exe")
                ?? throw new IOException("Установщик отсутствует.");
            using var buffer = new MemoryStream(); await resource.CopyToAsync(buffer);
            byte[] data = buffer.ToArray();
            if (Convert.ToHexString(SHA256.HashData(data)) != ExpectedSha256) throw new IOException("Контрольная сумма установщика не совпала.");
            Directory.CreateDirectory(dir);
            using (var file = new FileStream(exe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) await file.WriteAsync(data);
            using var process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })
                ?? throw new IOException("Не удалось запустить установщик.");
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new IOException("Код завершения " + process.ExitCode);
            return true;
        } catch (Exception e) {
            MessageBox.Show(owner, "Установка не завершена. " + e.Message, "WebView2", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        } finally {
            installing = false;
            try { if (File.Exists(exe)) File.Delete(exe); if (Directory.Exists(dir)) Directory.Delete(dir); } catch { }
        }
    }
}
