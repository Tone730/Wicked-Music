using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

namespace Vesper
{
    internal sealed class WickedUpdateInfo
    {
        public Version Version { get; set; }
        public string TagName { get; set; }
        public string ReleaseNotes { get; set; }
        public string ZipUrl { get; set; }
        public string ChecksumUrl { get; set; }
    }

    internal static class WickedUpdater
    {
        private const string ReleasesApi = "https://api.github.com/repos/Tone730/Wicked-Music/releases/latest";
        private const string PackageName = "WickedMusic-Windows-x64.zip";
        private const string ChecksumName = "WickedMusic-Windows-x64.zip.sha256";

        public static async Task<WickedUpdateInfo> CheckAsync()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var client = new WebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "Wicked-Music-Updater";
                client.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                string json = await client.DownloadStringTaskAsync(ReleasesApi).ConfigureAwait(false);
                var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                var release = serializer.Deserialize<Dictionary<string, object>>(json);
                if (release == null || Convert.ToBoolean(release["draft"]) || Convert.ToBoolean(release["prerelease"]))
                    return null;

                string tag = Convert.ToString(release["tag_name"]);
                string versionText = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;
                Version version;
                if (!Version.TryParse(versionText, out version)) return null;

                var assets = release["assets"] as System.Collections.IEnumerable;
                if (assets == null) return null;
                string zipUrl = null;
                string checksumUrl = null;
                foreach (var item in assets)
                {
                    var asset = item as Dictionary<string, object>;
                    if (asset == null) continue;
                    string name = Convert.ToString(asset.ContainsKey("name") ? asset["name"] : null);
                    string url = Convert.ToString(asset.ContainsKey("browser_download_url") ? asset["browser_download_url"] : null);
                    if (string.Equals(name, PackageName, StringComparison.Ordinal)) zipUrl = url;
                    if (string.Equals(name, ChecksumName, StringComparison.Ordinal)) checksumUrl = url;
                }
                if (string.IsNullOrWhiteSpace(zipUrl) || string.IsNullOrWhiteSpace(checksumUrl)) return null;

                return new WickedUpdateInfo
                {
                    Version = version,
                    TagName = tag,
                    ReleaseNotes = Convert.ToString(release.ContainsKey("body") ? release["body"] : ""),
                    ZipUrl = zipUrl,
                    ChecksumUrl = checksumUrl
                };
            }
        }

        private static bool IsExpectedReleaseAssetUrl(string value, string tagName, string assetName)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(tagName) ||
                !Uri.TryCreate(value, UriKind.Absolute, out uri)) return false;

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
                !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;

            string expectedPath = "/Tone730/Wicked-Music/releases/download/" +
                Uri.EscapeDataString(tagName) + "/" + assetName;
            return string.Equals(uri.AbsolutePath, expectedPath, StringComparison.Ordinal);
        }

        public static async Task<string> DownloadAndStageAsync(WickedUpdateInfo update, string installDirectory, int parentProcessId)
        {
            if (update == null) throw new ArgumentNullException("update");
            if (string.IsNullOrWhiteSpace(installDirectory) || !Directory.Exists(installDirectory))
                throw new InvalidOperationException("The application install folder could not be located.");
            if (update.Version == null || !IsExpectedReleaseAssetUrl(update.ZipUrl, update.TagName, PackageName))
                throw new InvalidOperationException("The update package URL does not match the official Wicked Music release asset.");
            if (!IsExpectedReleaseAssetUrl(update.ChecksumUrl, update.TagName, ChecksumName))
                throw new InvalidOperationException("The update checksum URL does not match the official Wicked Music release asset.");

            bool requiresElevation = false;
            // Use a unique CreateNew probe so an existing user file can never be truncated.
            string writeProbe = Path.Combine(installDirectory, ".wicked-update-write-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (new FileStream(writeProbe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            }
            catch (UnauthorizedAccessException)
            {
                requiresElevation = true;
            }
            catch (System.Security.SecurityException)
            {
                requiresElevation = true;
            }
            finally
            {
                try { if (File.Exists(writeProbe)) File.Delete(writeProbe); } catch { }
            }
            string updateRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WickedMusic", "Updates");
            Directory.CreateDirectory(updateRoot);
            string zipPath = Path.Combine(updateRoot, "WickedMusic-" + update.Version + ".zip");
            string checksumPath = zipPath + ".sha256";
            string downloadId = Guid.NewGuid().ToString("N");
            string zipDownloadPath = zipPath + "." + downloadId + ".download";
            string checksumDownloadPath = checksumPath + "." + downloadId + ".download";
            try
            {
                using (var client = new WebClient())
                {
                    client.Headers[HttpRequestHeader.UserAgent] = "Wicked-Music-Updater";
                    await client.DownloadFileTaskAsync(update.ZipUrl, zipDownloadPath).ConfigureAwait(false);
                    await client.DownloadFileTaskAsync(update.ChecksumUrl, checksumDownloadPath).ConfigureAwait(false);
                }

                string expected = File.ReadAllText(checksumDownloadPath).Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                if (expected == null || expected.Length != 64 || expected.Any(c => !Uri.IsHexDigit(c)))
                    throw new InvalidDataException("The release checksum file is invalid.");
                string actual;
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(zipDownloadPath))
                    actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The update package failed SHA-256 verification. Nothing was installed.");

                // Keep the previous staged package until the new download has passed checksum validation.
                if (File.Exists(zipPath))
                    File.Replace(zipDownloadPath, zipPath, null);
                else
                    File.Move(zipDownloadPath, zipPath);

                if (File.Exists(checksumPath))
                    File.Replace(checksumDownloadPath, checksumPath, null);
                else
                    File.Move(checksumDownloadPath, checksumPath);
            }
            catch
            {
                try { if (File.Exists(zipDownloadPath)) File.Delete(zipDownloadPath); } catch { }
                try { if (File.Exists(checksumDownloadPath)) File.Delete(checksumDownloadPath); } catch { }
                throw;
            }

            string scriptPath = Path.Combine(updateRoot, "install-update-" + Guid.NewGuid().ToString("N") + ".ps1");
            string encodedInstall = Convert.ToBase64String(Encoding.UTF8.GetBytes(installDirectory));
            string encodedZip = Convert.ToBase64String(Encoding.UTF8.GetBytes(zipPath));
            string encodedExe = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.Combine(installDirectory, "WickedMusic.exe")));
            string script = @"$ErrorActionPreference = 'Stop'
$install = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + encodedInstall + @"'))
$zip = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + encodedZip + @"'))
$exe = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + encodedExe + @"'))
$pidToWait = " + parentProcessId + @"
$root = Join-Path $env:LOCALAPPDATA 'WickedMusic\Updates'
$stage = Join-Path $root ('stage-' + [Guid]::NewGuid().ToString('N'))
$backup = Join-Path $root ('backup-' + [Guid]::NewGuid().ToString('N'))
$log = Join-Path $root 'installer.log'
$changed = New-Object System.Collections.Generic.List[string]
try {
    try { Wait-Process -Id $pidToWait -Timeout 90 -ErrorAction SilentlyContinue } catch {}
    if (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) { throw 'Wicked Music did not close in time; no files were changed.' }
    if (-not (Test-Path -LiteralPath $install -PathType Container)) { throw 'Install directory no longer exists.' }
    New-Item -ItemType Directory -Path $stage,$backup -Force | Out-Null
    Expand-Archive -LiteralPath $zip -DestinationPath $stage -Force
    $files = Get-ChildItem -LiteralPath $stage -File -Recurse
    if ($files.Count -eq 0 -or -not (Test-Path -LiteralPath (Join-Path $stage 'WickedMusic.exe'))) { throw 'Update package layout is invalid.' }
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($stage.Length).TrimStart('\')
        $destination = Join-Path $install $relative
        $backupFile = Join-Path $backup $relative
        $parent = Split-Path -Parent $destination
        if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
        if (Test-Path -LiteralPath $destination -PathType Leaf) {
            $backupParent = Split-Path -Parent $backupFile
            if (-not (Test-Path -LiteralPath $backupParent)) { New-Item -ItemType Directory -Path $backupParent -Force | Out-Null }
            Copy-Item -LiteralPath $destination -Destination $backupFile -Force
        }
        $changed.Add($relative)
        Copy-Item -LiteralPath $file.FullName -Destination $destination -Force
    }
    Add-Content -LiteralPath $log -Value ('[' + (Get-Date -Format o) + '] Installed update successfully.')
    Start-Process -FilePath $exe -WorkingDirectory $install
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
    exit 0
}
catch {
    Add-Content -LiteralPath $log -Value ('[' + (Get-Date -Format o) + '] Update failed: ' + $_.Exception.Message)
    foreach ($relative in $changed) {
        $destination = Join-Path $install $relative
        $backupFile = Join-Path $backup $relative
        if (Test-Path -LiteralPath $backupFile -PathType Leaf) {
            Copy-Item -LiteralPath $backupFile -Destination $destination -Force -ErrorAction SilentlyContinue
        } else {
            Remove-Item -LiteralPath $destination -Force -ErrorAction SilentlyContinue
        }
    }
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
    exit 1
}";
            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
            var start = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + scriptPath + "\"",
                UseShellExecute = requiresElevation,
                Verb = requiresElevation ? "runas" : "",
                CreateNoWindow = !requiresElevation,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = updateRoot
            };
            Process.Start(start);
            return scriptPath;
        }
    }
}