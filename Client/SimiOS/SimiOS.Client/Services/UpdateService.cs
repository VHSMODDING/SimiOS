/*
This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
If a copy of the MPL was not distributed with this file, You can obtain one at
http://mozilla.org/MPL/2.0/.
*/

using FSO.Common.Utils;
using Newtonsoft.Json;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace SimiOS.Client.Services
{
    /// <summary>
    /// SimiOS updates, from the player's own server (UPDATE_URL):
    ///   latest.json      the newest version: its number, notes, and one package per platform (file, size, SHA-256)
    ///   latest.json.sig  latest.json signed with the publisher's private key (ECDSA P-256, base64)
    ///   the packages     SimiOS-x.y.z-mac.zip (the app) and SimiOS-Setup-x.y.z.exe (the Windows installer)
    /// The site is HTTPS, and on top of that nothing is trusted unless latest.json's signature matches the public key built
    /// into the game, and a downloaded package's SHA-256 matches the one in that signed file.
    /// Published with Packaging/publish-update.sh. Checked at each launch; installing is the player's choice.
    /// </summary>
    public static class UpdateService
    {
        /// <summary>The update folder on SimiOS's server (SIMIOS_UPDATE_URL replaces it for tests).</summary>
        public static readonly string UPDATE_URL = Environment.GetEnvironmentVariable("SIMIOS_UPDATE_URL") ?? "https://www.lutralink.com/UpdateSimiOS/";

        /// <summary>The publisher's public key (its private half stays on the publisher's computer, ~/.simios/update-key.pem).</summary>
        private const string PUBLIC_KEY = @"-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEujQasUCa+CTCpXdq9Jrq+fM0zxRL
1Oa8WtNFwu4POTJ8o42ELXDt97ExEUj5GUMyy72HSUo3eh23vDdPbMidRg==
-----END PUBLIC KEY-----";

        public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Installing, Failed }

        public class Package
        {
            [JsonProperty("file")] public string File;
            [JsonProperty("sha256")] public string Sha256;
            [JsonProperty("size")] public long Size;
            /// <summary>Where to download it, relative to UPDATE_URL (the server's gate, simios/get.php); else the file beside latest.json.</summary>
            [JsonProperty("url")] public string Url;
        }

        public class Manifest
        {
            [JsonProperty("version")] public string Version;
            [JsonProperty("date")] public string Date;
            [JsonProperty("notes_fr")] public string NotesFR;
            [JsonProperty("notes_en")] public string NotesEN;
            [JsonProperty("mac")] public Package Mac;
            [JsonProperty("windows")] public Package Windows;
            public string Notes => Utils.Lang.T(NotesFR ?? NotesEN ?? "", NotesEN ?? NotesFR ?? "");
            public Package ForThisComputer => OperatingSystem.IsMacOS() ? Mac : OperatingSystem.IsWindows() ? Windows : null;
        }

        /// <summary>
        /// The game's key for the server's gate (simios/get.php, which keeps the game's files from direct links: only
        /// the site's code or this key get them). The server only holds its SHA-256.
        /// </summary>
        private const string DOWNLOAD_KEY = "REVOKED_SERVER_KEY";

        public static UpdateState State { get; private set; } = UpdateState.Idle;
        public static Manifest Latest { get; private set; }
        /// <summary>Download progress, 0 to 1.</summary>
        public static float Progress { get; private set; }
        public static string Error { get; private set; }
        /// <summary>Raised on the game thread whenever the state changes.</summary>
        public static event Action Changed;

        private static readonly HttpClient Http = MakeClient();

        /// <summary>
        /// The client says who it is: the server's protection (o2switch's Tiger Protect) answers 429 "too many requests"
        /// to any request without a User-Agent.
        /// </summary>
        private static HttpClient MakeClient()
        {
            var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SimiOS/" + SimiOSVersion.Current);
            return http;
        }

        private static void Set(UpdateState state, string error = null)
        {
            if (state == UpdateState.Failed) Utils.TestMode.Log("update failed: " + error);
            State = state;
            Error = error;
            GameThread.NextUpdate(_ => Changed?.Invoke());
        }

        /// <summary>Looks for a newer version (in the background).</summary>
        public static void Check()
        {
            if (State == UpdateState.Checking || State == UpdateState.Downloading || State == UpdateState.Installing) return;
            Set(UpdateState.Checking);
            Task.Run(async () =>
            {
                try
                {
                    var stamp = "?t=" + DateTime.UtcNow.Ticks; //(no stale copy from a cache on the way)
                    using (var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15)))
                    {
                        var json = await Http.GetByteArrayAsync(UPDATE_URL + "latest.json" + stamp, cts.Token);
                        var sig = (await Http.GetStringAsync(UPDATE_URL + "latest.json.sig" + stamp, cts.Token)).Trim();
                        if (!Verify(json, Convert.FromBase64String(sig))) { Set(UpdateState.Failed, "signature"); return; }
                        var manifest = JsonConvert.DeserializeObject<Manifest>(Encoding.UTF8.GetString(json));
                        Latest = manifest;
                        var newer = manifest?.Version != null && Compare(manifest.Version, SimiOSVersion.Current) > 0 && manifest.ForThisComputer != null;
                        Set(newer ? UpdateState.Available : UpdateState.UpToDate);
                        Utils.TestMode.Log("update: server has " + manifest?.Version + ", this is " + SimiOSVersion.Current + " -> " + State);
                        //(tests: SIMIOS_TEST_UPDATE=install installs it at once)
                        if (newer && Environment.GetEnvironmentVariable("SIMIOS_TEST_UPDATE") == "install") GameThread.NextUpdate(_ => Install());
                    }
                }
                catch (Exception e)
                {
                    Set(UpdateState.Failed, e.Message); //(no network, no update published yet...: the game carries on)
                }
            });
        }

        private static bool Verify(byte[] data, byte[] signature)
        {
            try
            {
                using (var key = ECDsa.Create())
                {
                    key.ImportFromPem(PUBLIC_KEY);
                    return key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>Compares version numbers ("1.2.10" &gt; "1.2.9").</summary>
        public static int Compare(string a, string b)
        {
            int[] Parse(string v)
            {
                var parts = (v ?? "0").Split('-')[0].Split('.');
                var result = new int[4];
                for (int i = 0; i < Math.Min(4, parts.Length); i++) int.TryParse(parts[i], out result[i]);
                return result;
            }
            var x = Parse(a); var y = Parse(b);
            for (int i = 0; i < 4; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
            return 0;
        }

        /// <summary>Downloads the update, checks it, then installs it: the game closes and the new version starts.</summary>
        public static void Install()
        {
            var package = Latest?.ForThisComputer;
            if (State != UpdateState.Available || package == null) return;
            Set(UpdateState.Downloading);
            Progress = 0;
            Task.Run(async () =>
            {
                try
                {
                    var dir = Path.Combine(Path.GetTempPath(), "SimiOS-update-" + Latest.Version);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    Directory.CreateDirectory(dir);
                    var file = Path.Combine(dir, Path.GetFileName(package.File));
                    var url = string.IsNullOrEmpty(package.Url) ? new Uri(new Uri(UPDATE_URL), Uri.EscapeDataString(package.File)) : new Uri(new Uri(UPDATE_URL), package.Url);
                    var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.Add("X-SimiOS-Key", DOWNLOAD_KEY);
                    using (var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead))
                    {
                        response.EnsureSuccessStatusCode();
                        var total = response.Content.Headers.ContentLength ?? package.Size;
                        using (var input = await response.Content.ReadAsStreamAsync())
                        using (var output = File.Create(file))
                        {
                            var buffer = new byte[1 << 16];
                            long done = 0; int read;
                            while ((read = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                            {
                                await output.WriteAsync(buffer, 0, read);
                                done += read;
                                if (total > 0) Progress = Math.Min(1, done / (float)total);
                            }
                        }
                    }
                    //only the exact file that was published and signed
                    string hash;
                    using (var stream = File.OpenRead(file)) hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
                    if (!string.Equals(hash, package.Sha256?.Trim(), StringComparison.OrdinalIgnoreCase)) { Set(UpdateState.Failed, "checksum"); return; }

                    Set(UpdateState.Installing);
                    if (OperatingSystem.IsMacOS()) InstallMac(file, dir);
                    else if (OperatingSystem.IsWindows()) InstallWindows(file);
                    GameThread.NextUpdate(_ => FSO.Client.GameFacade.Game.Exit());
                }
                catch (Exception e)
                {
                    Set(UpdateState.Failed, e.Message);
                }
            });
        }

        /// <summary>
        /// macOS: unzips the new SimiOS.app, then a small script, once the game has quit, moves the player's data
        /// (Contents/Data) into it, swaps it in for this app (the old one kept as SimiOS.previous.app) and opens it.
        /// If the swap can't be done, the old app is put back as it was, data included.
        /// </summary>
        private static void InstallMac(string zip, string dir)
        {
            var unzipped = Path.Combine(dir, "unzipped");
            Directory.CreateDirectory(unzipped);
            Run("/usr/bin/ditto", "-x", "-k", zip, unzipped);
            var newApp = Path.Combine(unzipped, "SimiOS.app");
            if (!Directory.Exists(newApp)) throw new Exception("no SimiOS.app in the update");
            var app = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..")).TrimEnd('/');
            if (!app.EndsWith(".app")) throw new Exception("not running from an app");
            var script = Path.Combine(dir, "install.sh");
            File.WriteAllText(script, @"#!/bin/sh
PID=""$1""; NEW=""$2""; APP=""$3""
LOG=""$HOME/Library/Logs/SimiOS/install.log""
mkdir -p ""$(dirname ""$LOG"")""
exec >>""$LOG"" 2>&1
echo ""--- install $(date) pid=$PID ---""
set -x
# Force the restart: give the old app a short grace to quit cleanly, then kill
# it, so a lingering thread (Game.Exit not fully terminating) can never block
# the swap. The update always goes through.
i=0
while kill -0 ""$PID"" 2>/dev/null; do
    sleep 0.5; i=$((i + 1))
    if [ ""$i"" -ge 6 ]; then echo ""forcing quit of pid $PID""; kill -9 ""$PID"" 2>/dev/null; sleep 1; break; fi
done
PREV=""$(dirname ""$APP"")/SimiOS.previous.app""
rm -rf ""$PREV""
mv ""$APP"" ""$PREV"" || { echo ""could not move old app aside""; open ""$APP""; exit 1; }
if [ -d ""$PREV/Contents/Data"" ]; then mv ""$PREV/Contents/Data"" ""$NEW/Contents/Data""; fi
if ! mv ""$NEW"" ""$APP""; then
    echo ""could not move new app into place; rolling back""
    mv ""$NEW/Contents/Data"" ""$PREV/Contents/Data"" 2>/dev/null
    mv ""$PREV"" ""$APP""
fi
xattr -dr com.apple.quarantine ""$APP"" 2>/dev/null
echo ""opening $APP""
open ""$APP"" || echo ""open failed: $?""
echo ""--- done $(date) ---""
");
            var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
            foreach (var arg in new[] { script, Environment.ProcessId.ToString(), newApp, app }) start.ArgumentList.Add(arg);
            Process.Start(start);
        }

        /// <summary>Windows: runs the new installer silently; it keeps the Data folder and starts the game again.</summary>
        private static void InstallWindows(string setup)
        {
            Process.Start(new ProcessStartInfo(setup, "/SILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true });
        }

        private static void Run(string exe, params string[] args)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardError = true };
            foreach (var arg in args) start.ArgumentList.Add(arg);
            using (var p = Process.Start(start))
            {
                p.WaitForExit();
                if (p.ExitCode != 0) throw new Exception(exe + " failed: " + p.StandardError.ReadToEnd());
            }
        }
    }
}
