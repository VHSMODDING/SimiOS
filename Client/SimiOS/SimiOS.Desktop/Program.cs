using FSO.Client;
using FSO.Common;
using FSO.LotView;
using SimiOS.Client;
using SimiOS.Windows.GameLocator;
using SimiOS.Windows.UI;
using SimiOS.Windows.Utils;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Eto.Forms;

namespace SimiOS.Windows
{
    /// <summary>
    /// Cross-platform entry point for SimiOS (Linux/macOS/Windows with OpenGL)
    /// </summary>
    public static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            Directory.SetCurrentDirectory(baseDir);
            
            OperatingSystem os = Environment.OSVersion;
            PlatformID pid = os.Platform;
            bool linux = pid == PlatformID.MacOSX || pid == PlatformID.Unix;
            
            if (linux && Directory.Exists("/Users"))
                MonogameLinker.AssemblyDir = "Monogame/MacOS/";
            else if (linux)
                MonogameLinker.AssemblyDir = "Monogame/Linux/";
            else
                MonogameLinker.AssemblyDir = "./";
            
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

            string userDir;
            var myDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (OperatingSystem.IsMacOS())
            {
                //SimiOS keeps the player's data (saves, settings, caches) inside its own app: SimiOS.app/Contents/Data
                //(the user's choice). Run from elsewhere (a development build run with dotnet), Application Support.
                var support = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/Application Support/");
                var bundleData = AppBundleDataDir();
                //downloaded and still marked as from the internet, macOS runs the app from a read-only copy
                //(App Translocation): lift the mark from the real app and start that one instead
                if (bundleData != null && AppContext.BaseDirectory.Contains("/AppTranslocation/") && RelaunchUntranslocated()) return;
                if (bundleData != null && !CanWrite(bundleData)) bundleData = null; //(a read-only place: Application Support)
                if (bundleData != null)
                {
                    userDir = bundleData;
                    //the installed game (in an Applications folder) takes over the data kept outside before, once;
                    //a build elsewhere (bin/Release, replaced at each build) never does, so it can't swallow the saves
                    if (AppContext.BaseDirectory.Replace('\\', '/').Contains("/Applications/"))
                        MoveUserDir(Path.Combine(support, "SimiOS/"), userDir);
                }
                else userDir = Path.Combine(support, "SimiOS/");
            }
            else if (!string.IsNullOrEmpty(myDocs))
            {
                userDir = Path.Combine(myDocs, "SimiOS/");
            }
            else
            {
                // fallback for Linux: use ~/.local/share/SimiOS or ~/SimiOS
                var localShare = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localShare))
                {
                    userDir = Path.Combine(localShare, "SimiOS/");
                }
                else
                {
                    // fallback to home if nothing else ~/SimiOS
                    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    userDir = Path.Combine(home, "SimiOS/");
                }
            }
            //a second copy of the game with its own data (multiplayer tests on one computer)
            var userDirOverride = Environment.GetEnvironmentVariable("SIMIOS_USERDIR");
            if (!string.IsNullOrEmpty(userDirOverride)) userDir = userDirOverride.TrimEnd('/') + "/";
            userDir = userDir.Replace('\\', '/');
            FSOEnvironment.UserDir = userDir;
            Directory.CreateDirectory(FSOEnvironment.UserDir);

            ILocator gameLocator;
            if (linux && Directory.Exists("/Users"))
                gameLocator = new MacOSLocator();
            else if (linux)
                gameLocator = new LinuxLocator();
            else
                gameLocator = new WindowsLocator();

            // default to OpenGL on all platforms for the Desktop build
            var useDX = false;

            // path priority: 1. Command line (set later), 2. config.ini, 3. Auto-detect
            string? path = null;
            bool pathProvidedViaCommandLine = false;
            var configPath = GlobalSettings.Default.TS1HybridPath;
            if (!string.IsNullOrEmpty(configPath) && configPath != "D:/Games/The Sims/" && 
                File.Exists(Path.Combine(configPath, "GameData", "Behavior.iff")))
            {
                path = configPath;
            }

            FSOEnvironment.Enable3D = false;
            bool ide = false;
            bool aa = false;
            bool jit = false;
            
            #region User resolution parameters

            FSOEnvironment.Args = string.Join(" ", args);

            //SimiOS: 3D chosen in the settings (UISettingsDialog), as well as with -3d
            if (GlobalSettings.Default.GlobalGraphicsMode == 2) FSOEnvironment.Enable3D = true; //2: GlobalGraphicsMode.Full3D
            foreach (var arg in args)
            {
                if (arg.Length > 0 && arg[0] == '-')
                {
                    var cmd = arg.Substring(1);
                    if (cmd.StartsWith("lang"))
                    {
                        GlobalSettings.Default.LanguageCode = byte.Parse(cmd.Substring(4));
                    }
                    else if (cmd.StartsWith("hz")) GlobalSettings.Default.TargetRefreshRate = int.Parse(cmd.Substring(2));
                    else
                    {
                        //normal style param
                        switch (cmd)
                        {
                            case "ide":
                                ide = true;
                                break;
                            case "3d":
                                FSOEnvironment.Enable3D = true;
                                break;
                            case "aa":
                                aa = true;
                                break;
                            case "jit":
                                jit = true;
                                break;
                            case "dx":
                            case "dx11":
                                // Allow forcing DX on Windows even in Desktop build
                                if (!linux)
                                    useDX = true;
                                else
                                    Console.WriteLine("Warning: DirectX is not available on Linux/macOS. Using OpenGL.");
                                break;
                            case "gl":
                            case "ogl":
                                useDX = false;
                                break;
                            case "touch":
                                FSOEnvironment.SoftwareKeyboard = true;
                                break;
                            case "nosound":
                                FSOEnvironment.NoSound = true;
                                break;
                            case string s when s.StartsWith("path"): //The Sims path (highest priority)
                                if (s.Length > 4)
                                {
                                    path = s.Substring(4).Trim('"').Replace('\\', '/');
                                    if (!path.EndsWith("/")) path += "/";
                                    pathProvidedViaCommandLine = true;
                                }
                                break;
                        }
                    }
                }
            }
            #endregion

            // macOS: no launcher window. The Sims installation is found on its own (or picked once
            // with macOS's folder picker if none is found) and the language follows the computer's;
            // both can be changed in the game (first start window, settings), which restarts it.
            var setupWindow = OperatingSystem.IsMacOS(); //Windows: see SimiOS.Windows
            if (setupWindow && !pathProvidedViaCommandLine)
            {
                //first start: the player says where The Sims 1 is (the picker opens on an installation
                //found on this Mac, if any)
                var firstStart = !GlobalSettings.Default.TS1InstallationConfigured;
                if (firstStart || path == null || !GameSetupDialog.IsGameFolder(path))
                {
                    try
                    {
                        path = gameLocator.GetAllTheSims1Installations()
                            .Select(x => x.path.Replace('\\', '/'))
                            .OrderBy(x => GameSetupDialog.MissingPacks(x).Count)
                            .FirstOrDefault(GameSetupDialog.IsGameFolder);
                    }
                    catch (Exception) { path = null; }
                }
                //every installation found: shortcuts in the game's own folder browser
                try
                {
                    SimiOS.Client.Utils.GameSetup.Detected = gameLocator.GetAllTheSims1Installations()
                        .Select(x => x.path.Replace('\\', '/')).Where(GameSetupDialog.IsGameFolder).Distinct().ToList();
                }
                catch (Exception) { }
                //the folder is checked in the game (first start window); macOS's picker only if
                //no installation could be found at all
                var suggested = path;
                while (path == null || !GameSetupDialog.IsGameFolder(path))
                {
                    var french = SimiOS.Client.Utils.SystemLanguage.French;
                    path = SimiOS.Client.Utils.GameSetup.ChooseFolder(french
                        ? "Bienvenue dans SimiOS ! Où sont installés Les Sims 1 ? Choisissez le dossier principal du jeu (Complete ou Legacy Collection)."
                        : "Welcome to SimiOS! Where is The Sims 1 installed? Choose the game's main folder (Complete or Legacy Collection).", suggested);
                    if (path == null) return; //cancelled: quit
                }
                if (!path.EndsWith("/")) path += "/";
                GlobalSettings.Default.ShowLauncher = false;
                //first start: the game language is the computer's
                if (GlobalSettings.Default.LanguageCode == 0) GlobalSettings.Default.LanguageCode = SimiOS.Client.Utils.SystemLanguage.GameLanguageCode();
                pathProvidedViaCommandLine = true;
                SaveInstallationConfig(path, false);
            }

            // If no path provided via command line, check if we need to configure installation
            if (!pathProvidedViaCommandLine)
            {
                // Check if installation has already been configured
                if (!GlobalSettings.Default.TS1InstallationConfigured || string.IsNullOrEmpty(path))
                {
                    var installations = gameLocator.GetAllTheSims1Installations();

                    if (installations.Count == 0)
                    {
                        // No installations found - show GUI to allow browsing
                        Console.WriteLine("No installations auto-detected. Opening selection dialog...");
                        
                        try
                        {
                            // Save current directory - Eto.Forms file dialogs on Linux (GTK) can change the working directory
                            var savedDir = Directory.GetCurrentDirectory();
                            
                            InstallationSelectionResult? result = null;
                            using (var app = new Application(Eto.Platform.Detect))
                            {
                                using (var dialog = new InstallationSelectorDialog(new System.Collections.Generic.List<InstallationInfo>()))
                                {
                                    result = dialog.ShowModal();
                                    dialog.Visible = false;
                                }
                                // Process pending events to ensure dialog is fully closed
                                app.RunIteration();
                            }
                            
                            // Restore current directory after dialog closes
                            Directory.SetCurrentDirectory(savedDir);

                            if (result != null)
                            {
                                // Normalize path - ensure it ends with /
                                path = result.Path.Replace('\\', '/');
                                if (!path.EndsWith("/")) path += "/";
                                SaveInstallationConfig(path, result.IsSteam);
                                Console.WriteLine($"Selected: {path}");
                            }
                            else
                            {
                                Console.WriteLine("Installation selection cancelled.");
                                Environment.Exit(0);
                            }
                        }
                        catch (Exception ex)
                        {
                            // GUI failed, show console error
                            Console.WriteLine("GUI unavailable. Could not find The Sims 1 installation.");
                            Console.WriteLine("Please use the -path argument to specify the location:");
                            Console.WriteLine("  ./SimiOS -path\"/path/to/The Sims/\"");
                            Console.WriteLine();
                            Console.WriteLine("Common locations:");
                            if (linux && Directory.Exists("/Users"))
                            {
                                Console.WriteLine("  Steam: ~/Library/Application Support/Steam/steamapps/common/The Sims/");
                                Console.WriteLine("  Wine: ~/.wine/drive_c/Program Files/Maxis/The Sims/");
                            }
                            else if (linux)
                            {
                                Console.WriteLine("  Steam Play/Proton: ~/.steam/steam/steamapps/common/The Sims/");
                                Console.WriteLine("  Wine: ~/.wine/drive_c/Program Files/Maxis/The Sims/");
                            }
                            Environment.Exit(1);
                        }
                    }
                    else if (installations.Count == 1)
                    {
                        // Single installation - auto-select
                        path = installations[0].path;
                        var isSteam = installations[0].type == TS1InstallationType.Steam;
                        Console.WriteLine($"Auto-detected installation: {installations[0].description}");
                        Console.WriteLine($"Path: {path}");
                        SaveInstallationConfig(path, isSteam);
                    }
                    else
                    {
                        // Multiple installations - show GUI selector
                        var installInfos = installations
                            .Select(i => new InstallationInfo(i.description, i.path, i.type))
                            .ToList();

                        Console.WriteLine($"Found {installations.Count} installations. Showing selection dialog...");
                        
                        try
                        {
                            // Save current directory - Eto.Forms file dialogs on Linux (GTK) can change the working directory
                            var savedDir = Directory.GetCurrentDirectory();
                            
                            InstallationSelectionResult? result = null;
                            using (var app = new Application(Eto.Platform.Detect))
                            {
                                using (var dialog = new InstallationSelectorDialog(installInfos))
                                {
                                    result = dialog.ShowModal();
                                    dialog.Visible = false;
                                }
                                // Process pending events to ensure dialog is fully closed
                                app.RunIteration();
                            }
                            
                            // Restore current directory after dialog closes
                            Directory.SetCurrentDirectory(savedDir);

                            if (result != null)
                            {
                                // Normalize path - ensure it ends with /
                                path = result.Path.Replace('\\', '/');
                                if (!path.EndsWith("/")) path += "/";
                                SaveInstallationConfig(path, result.IsSteam);
                                Console.WriteLine($"Selected: {path}");
                            }
                            else
                            {
                                Console.WriteLine("Installation selection cancelled.");
                                Environment.Exit(0);
                            }
                        }
                        catch (Exception ex)
                        {
                            // GUI failed, fall back to console selection
                            Console.WriteLine("GUI unavailable, using console selection:");
                            Console.WriteLine();
                            for (int i = 0; i < installations.Count; i++)
                            {
                                Console.WriteLine($"[{i + 1}] {installations[i].description}");
                                Console.WriteLine($"    {installations[i].path}");
                            }
                            Console.WriteLine();
                            Console.Write($"Select installation (1-{installations.Count}): ");
                            
                            if (int.TryParse(Console.ReadLine(), out int choice) && choice >= 1 && choice <= installations.Count)
                            {
                                path = installations[choice - 1].path;
                                SaveInstallationConfig(path, installations[choice - 1].type == TS1InstallationType.Steam);
                                Console.WriteLine($"Selected: {path}");
                            }
                            else
                            {
                                Console.WriteLine("Invalid selection.");
                                Environment.Exit(1);
                            }
                        }
                    }
                }
            }
            
            useDX = MonogameLinker.Link(useDX);

            // load DPI scale factor from config.ini 
            // users can customize via config.ini: (e.g. DPIScaleFactor=1.25 for 125% scaling)
            FSOEnvironment.DPIScaleFactor = GlobalSettings.Default.DPIScaleFactor;

            FSO.Files.ImageLoaderHelpers.BitmapFunction = BitmapReader;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            // DesktopGL uses the desktop shaders and hardware depth buffer.
            // The software-depth/iOS path requires a different rendering pipeline.
            FSOEnvironment.SoftwareDepth = false;
            FSOEnvironment.UseMRT = true;
            FSOEnvironment.GLVer = 3;

            if (path != null)
            {
                // Start the SDL window in logical points. SimiOSGame detects
                // the physical Retina drawable after the OpenGL context exists
                // and then applies the backing scale without enlarging the
                // window itself.
                if (OperatingSystem.IsMacOS())
                {
                    GlobalSettings.Default.DPIScaleFactor = 1;
                    // GraphicsWidth/Height are saved in UI units once the game runs (see
                    // SimiOSGame.ApplyMacRetinaDrawable), not window points: always open
                    // the window at a size that fits a laptop screen.
                    GlobalSettings.Default.GraphicsWidth = 1280;
                    GlobalSettings.Default.GraphicsHeight = 800;
                }

                FSOEnvironment.ContentDir = "Content/";
                FSOEnvironment.GFXContentDir = "Content/" + (useDX ? "DX/" : "OGL/");
                FSOEnvironment.Linux = linux;
                FSOEnvironment.DirectX = useDX;
                FSOEnvironment.GameThread = Thread.CurrentThread;
                if (GlobalSettings.Default.LanguageCode == 0) GlobalSettings.Default.LanguageCode = SimiOS.Client.Utils.SystemLanguage.GameLanguageCode();
                FSO.Files.Formats.IFF.Chunks.STR.DefaultLangCode = (FSO.Files.Formats.IFF.Chunks.STRLangCode)GlobalSettings.Default.LanguageCode;

                GlobalSettings.Default.StartupPath = path;
                GlobalSettings.Default.TS1HybridEnable = true;
                GlobalSettings.Default.TS1HybridPath = path;
                GlobalSettings.Default.ClientVersion = "0";
                // TS1 is a sprite renderer. The advanced FreeSO lighting adds
                // a heavy colour cast that does not match the original game.
                GlobalSettings.Default.LightingMode = 0;
                GlobalSettings.Default.AntiAlias = aa ? 1 : 0;
                GlobalSettings.Default.ComplexShaders = false;
                GlobalSettings.Default.EnableTransitions = true;

                if (ide)
                {
                    Console.WriteLine("Warning: Volcanic IDE is not available on this platform.");
                    Console.WriteLine("The IDE requires Windows. Continuing without IDE support.");
                }

                var assemblies = new FSO.SimAntics.JIT.Runtime.AssemblyStore();
                if (jit) assemblies.InitAOT();
                FSO.SimAntics.Engine.VMTranslator.INSTANCE = new FSO.SimAntics.JIT.Runtime.VMAOTTranslator(assemblies);

                var start = new GameStartProxy();
                start.Start(useDX);
            }
            else
            {
                Console.WriteLine("Error: Could not find The Sims 1 installation.");
                Console.WriteLine("Please use the -path argument to specify the location:");
                Console.WriteLine("  ./SimiOS -path\"/path/to/The Sims/\"");
                Console.WriteLine();
                Console.WriteLine("Common locations:");
                Console.WriteLine("  Steam Play/Proton: ~/.steam/steam/steamapps/common/The Sims/");
                Console.WriteLine("  Wine: ~/.wine/drive_c/Program Files/Maxis/The Sims/");
                Environment.Exit(1);
            }
        }

        /// <summary>
        /// Save installation configuration to settings
        /// </summary>
        private static void SaveInstallationConfig(string path, bool isSteam)
        {
            GlobalSettings.Default.TS1HybridPath = path;
            GlobalSettings.Default.TS1IsSteamInstall = isSteam;
            GlobalSettings.Default.TS1InstallationConfigured = true;
            GlobalSettings.Default.Save();
        }

        /// <summary>
        /// One-time copy of the old ~/Documents/SimiOS folder. Best effort: macOS may refuse
        /// to let the app read Documents, in which case the user starts with fresh settings.
        /// </summary>
        /// <summary>The data folder can be created and written to.</summary>
        private static bool CanWrite(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch (Exception) { return false; }
        }

        [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
        private static extern IntPtr CFURLCreateFromFileSystemRepresentation(IntPtr allocator, byte[] buffer, long length, bool isDirectory);
        [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
        private static extern bool CFURLGetFileSystemRepresentation(IntPtr url, bool resolveAgainstBase, byte[] buffer, long maxLength);
        [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
        private static extern void CFRelease(IntPtr obj);
        [DllImport("/System/Library/Frameworks/Security.framework/Security")]
        private static extern IntPtr SecTranslocateCreateOriginalPathForURL(IntPtr translocatedPath, out IntPtr error);

        /// <summary>
        /// Run from App Translocation's read-only copy: finds where the app really is (Downloads...), removes the
        /// quarantine mark from it (the player already chose to open it) and starts it from there. False if that failed.
        /// </summary>
        private static bool RelaunchUntranslocated()
        {
            try
            {
                var bundle = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../..")).TrimEnd('/');
                var bytes = System.Text.Encoding.UTF8.GetBytes(bundle);
                var url = CFURLCreateFromFileSystemRepresentation(IntPtr.Zero, bytes, bytes.Length, true);
                if (url == IntPtr.Zero) return false;
                var orig = SecTranslocateCreateOriginalPathForURL(url, out var error);
                CFRelease(url);
                if (error != IntPtr.Zero) CFRelease(error);
                if (orig == IntPtr.Zero) return false;
                var buf = new byte[4096];
                var ok = CFURLGetFileSystemRepresentation(orig, true, buf, buf.Length);
                CFRelease(orig);
                if (!ok) return false;
                var original = System.Text.Encoding.UTF8.GetString(buf, 0, Array.IndexOf(buf, (byte)0)).TrimEnd('/');
                if (!original.EndsWith(".app") || original == bundle || !Directory.Exists(original)) return false;
                Console.WriteLine("App Translocation: starting " + original + " instead");
                System.Diagnostics.Process.Start("/usr/bin/xattr", new[] { "-dr", "com.apple.quarantine", original })?.WaitForExit(20000);
                System.Diagnostics.Process.Start("/usr/bin/open", new[] { "-n", original });
                return true;
            }
            catch (Exception e)
            {
                Console.WriteLine("App Translocation: " + e.Message);
                return false;
            }
        }

        /// <summary>SimiOS.app/Contents/Data when running from a macOS app bundle, else null.</summary>
        private static string AppBundleDataDir()
        {
            var exeDir = AppContext.BaseDirectory.Replace('\\', '/').TrimEnd('/');
            if (!exeDir.EndsWith("/Contents/MacOS") || !exeDir.Contains(".app/")) return null;
            return Path.GetFullPath(Path.Combine(exeDir, "../Data/")).Replace('\\', '/');
        }

        /// <summary>Moves an old data folder into place, unless the new one already has data. Best effort.</summary>
        private static void MoveUserDir(string oldDir, string newDir)
        {
            try
            {
                var from = oldDir.TrimEnd('/', '\\');
                var to = newDir.TrimEnd('/', '\\');
                if (!Directory.Exists(from) || File.Exists(Path.Combine(to, "config.ini"))) return;
                if (Directory.Exists(to) && !Directory.EnumerateFileSystemEntries(to).Any()) Directory.Delete(to);
                if (!Directory.Exists(to)) { Directory.Move(from, to); return; }
                MigrateMacUserDir(oldDir, newDir); //(something there already: copy what is missing)
            }
            catch (Exception) { }
        }

        private static void MigrateMacUserDir(string oldDir, string newDir)
        {
            try
            {
                if (File.Exists(Path.Combine(newDir, "config.ini")) || !Directory.Exists(oldDir)) return;
                foreach (var file in Directory.GetFiles(oldDir, "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(newDir, Path.GetRelativePath(oldDir, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(file, target, false);
                }
            }
            catch (Exception)
            {
                //permission refused or partial copy: carry on with what we have
            }
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                var name = args.Name;
                if (name.StartsWith("FSO.Scripts"))
                {
                    return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.FullName == name);
                }
                else
                {
                    var assemblyName = args.Name.Substring(0, name.IndexOf(',')) + ".dll";
                    // Use absolute path based on application base directory
                    var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    var assemblyPath = Path.Combine(baseDir, MonogameLinker.AssemblyDir, assemblyName);
                    
                    if (File.Exists(assemblyPath))
                    {
                        var assembly = Assembly.LoadFrom(assemblyPath);
                        return assembly;
                    }
                    return null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject;
            if (exception is OutOfMemoryException)
            {
                Console.Error.WriteLine("=== FATAL ERROR ===");
                Console.Error.WriteLine("Out of Memory! SimiOS needs to close.");
                Console.Error.WriteLine(e.ExceptionObject.ToString());
            }
            else
            {
                Console.Error.WriteLine("=== FATAL ERROR ===");
                Console.Error.WriteLine("A fatal error occurred! Please report this issue on GitHub or Discord.");
                Console.Error.WriteLine(e.ExceptionObject.ToString());
            }
        }

        public static Tuple<byte[], int, int> BitmapReader(Stream str)
        {
            // Use ImageSharp for cross-platform image loading
            // System.Drawing.Common has issues with libgdiplus on Linux
            //
            // Windows GDI+ loads images as BGRA in memory (called "ARGB" confusingly)
            // then applies RGB->BGR swap, resulting in RGBA in memory.
            // We load directly as RGBA to match that final result.
            using (var image = Image.Load<Rgba32>(str))
            {
                var data = new byte[image.Width * image.Height * 4];
                image.CopyPixelDataTo(data);
                return new Tuple<byte[], int, int>(data, image.Width, image.Height);
            }
        }
    }
}
