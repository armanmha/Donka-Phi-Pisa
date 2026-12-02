using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using Debug = UnityEngine.Debug;

namespace DonkaPhiPisa.EditorTools
{
    /// <summary>
    /// Stops macOS asking "CS 180 Friendslop wants to use your confidential information stored in
    /// com.epicgames.sdk.connect..." after every new build.
    ///
    /// Why it asks: online play signs in to Epic with a device id that Epic keeps in your keychain, and the keychain only
    /// lets the app that saved it read it without asking. A Unity build isn't signed by anyone, so to macOS every new
    /// build is a different app, and "Always Allow" never sticks.
    ///
    /// The fix: sign every Mac build with the same certificate. Then each build is "the same app" and Always Allow
    /// sticks (and a player installing the game fresh is never asked: the game made the keychain item itself).
    ///   1. Once per computer: Tools > Donka Phi Pisa > Build > Create Mac Signing Certificate (a free, self-signed one
    ///      named "DonkaPhiPisa Signing" in your login keychain; no Apple account needed).
    ///   2. Every Mac build is then signed with it automatically, right after Unity builds it.
    ///   3. The first signed build asks one last time: click Always Allow.
    /// Without the certificate, builds just aren't signed (a warning says how to fix it); nothing breaks.
    /// This doesn't remove the "unidentified developer" warning on other people's Macs: that needs a paid Apple account.
    /// </summary>
    public class MacBuildSigning : IPostprocessBuildWithReport
    {
        public const string Identity = "DonkaPhiPisa Signing";
        private const string MenuCreate = "Tools/Donka Phi Pisa/Build/Create Mac Signing Certificate";
        private const string MenuSign = "Tools/Donka Phi Pisa/Build/Sign A Mac Build...";

        public int callbackOrder => 1000; // after anything else that changes the app

        /// <summary>After a Mac build: signs the .app with the team certificate, if this computer has it.</summary>
        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneOSX) return;
            if (UnityEngine.Application.platform != UnityEngine.RuntimePlatform.OSXEditor) return; // codesign is Mac-only
            string app = report.summary.outputPath;
            if (!app.EndsWith(".app") && Directory.Exists(app + ".app")) app += ".app";
            Sign(app);
        }

        /// <summary>Signs <paramref name="app"/> with the certificate. Returns whether it worked.</summary>
        public static bool Sign(string app)
        {
            if (!Directory.Exists(app)) { Debug.LogWarning($"[MacSigning] No app at {app}, so it wasn't signed."); return false; }
            if (!HasIdentity())
            {
                Debug.LogWarning($"[MacSigning] This Mac has no \"{Identity}\" certificate, so the build isn't signed and macOS " +
                                 $"will ask for keychain access again. Fix it once with {MenuCreate.Replace("/", " > ")}.");
                return false;
            }
            int code = Run("/usr/bin/codesign", $"--force --deep --sign \"{Identity}\" \"{app}\"", out string output);
            if (code != 0) { Debug.LogError($"[MacSigning] Couldn't sign {Path.GetFileName(app)}:\n{output}"); return false; }
            Debug.Log($"[MacSigning] Signed {Path.GetFileName(app)} with \"{Identity}\": the keychain won't ask again for this build " +
                      "(after the first time you click Always Allow).");
            return true;
        }

        /// <summary>Is the certificate (with its private key) in the keychain?</summary>
        public static bool HasIdentity()
        {
            Run("/usr/bin/security", "find-identity -p codesigning", out string output);
            return output.Contains($"\"{Identity}\"");
        }

        [MenuItem(MenuCreate, priority = 200)]
        private static void CreateCertificate()
        {
            if (HasIdentity())
            {
                EditorUtility.DisplayDialog("Mac signing", $"This Mac already has the \"{Identity}\" certificate. Mac builds are signed with it automatically.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Mac signing",
                    $"Make a free, self-signed code-signing certificate named \"{Identity}\" in your login keychain?\n\n" +
                    "Every Mac build will be signed with it, so macOS stops asking for keychain access after each build " +
                    "(click Always Allow once more on the next build). It's only for this Mac.", "Create", "Cancel")) return;

            string dir = Path.Combine(Path.GetTempPath(), "donkaphipisa-signing-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string pass = System.Guid.NewGuid().ToString("N");
            string script =
                "set -e\n" +
                $"cd \"{dir}\"\n" +
                "cat > cert.cnf <<'CNF'\n" +
                "[req]\ndistinguished_name=dn\nx509_extensions=ext\nprompt=no\n" +
                $"[dn]\nCN={Identity}\n" +
                "[ext]\nbasicConstraints=critical,CA:false\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=critical,codeSigning\n" +
                "CNF\n" +
                "/usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -days 3650 -keyout key.pem -out cert.pem -config cert.cnf\n" +
                $"/usr/bin/openssl pkcs12 -export -inkey key.pem -in cert.pem -name \"{Identity}\" -out cert.p12 -passout pass:{pass}\n" +
                $"/usr/bin/security import cert.p12 -k \"$HOME/Library/Keychains/login.keychain-db\" -P {pass} -T /usr/bin/codesign\n";
            int code = Run("/bin/bash", "-c " + Quote(script), out string output);
            try { Directory.Delete(dir, true); } catch { /* temp files: the OS clears them anyway */ }

            if (code == 0 && HasIdentity())
            {
                Debug.Log($"[MacSigning] Created \"{Identity}\". Mac builds are signed with it from now on.");
                EditorUtility.DisplayDialog("Mac signing", $"Done. Mac builds are now signed with \"{Identity}\".\n\nOn the next build, click Always Allow one last time.", "OK");
            }
            else
            {
                Debug.LogError($"[MacSigning] Couldn't create the certificate:\n{output}");
                EditorUtility.DisplayDialog("Mac signing", "Couldn't create the certificate. The Console has the details.", "OK");
            }
        }

        [MenuItem(MenuCreate, true)]
        private static bool OnMac() => UnityEngine.Application.platform == UnityEngine.RuntimePlatform.OSXEditor;

        [MenuItem(MenuSign, priority = 201)]
        private static void SignExisting()
        {
            string app = EditorUtility.OpenFolderPanel("Pick the Mac build (.app) to sign", "Builds", "");
            if (string.IsNullOrEmpty(app)) return;
            bool ok = Sign(app);
            EditorUtility.DisplayDialog("Mac signing", ok ? $"Signed {Path.GetFileName(app)}." : "Not signed. The Console says why.", "OK");
        }

        [MenuItem(MenuSign, true)]
        private static bool OnMacToo() => OnMac();

        private static string Quote(string s) => "'" + s.Replace("'", "'\\''") + "'";

        /// <summary>Runs a command and waits for it; returns its exit code, with its output (and errors) in <paramref name="output"/>.</summary>
        private static int Run(string file, string args, out string output)
        {
            try
            {
                using var p = new Process
                {
                    StartInfo = new ProcessStartInfo(file, args)
                    {
                        UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                    },
                };
                p.Start();
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                output = stdout + stderr;
                return p.ExitCode;
            }
            catch (System.Exception e)
            {
                output = e.Message;
                return -1;
            }
        }
    }
}
