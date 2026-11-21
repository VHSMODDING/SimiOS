using FSO.Client;
using FSO.Common;
using FSO.LotView;
using SimiOS.Client;
using SimiOS.Windows.GameLocator;
using SimiOS.Windows.UI;
using SimiOS.Windows.Utils;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Eto.Forms;
using Application = Eto.Forms.Application;
using DialogResult = Eto.Forms.DialogResult;
using MessageBox = Eto.Forms.MessageBox;
using MessageBoxButtons = Eto.Forms.MessageBoxButtons;

namespace SimiOS.Windows
{
#if WINDOWS || LINUX
    /// <summary>
    /// The main class.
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
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

            OperatingSystem os = Environment.OSVersion;
            PlatformID pid = os.Platform;

            ILocator gameLocator;
            bool linux = pid == PlatformID.MacOSX || pid == PlatformID.Unix;
            if (linux && Directory.Exists("/Users"))
                gameLocator = new MacOSLocator();
            else if (linux)
                gameLocator = new LinuxLocator();
            else
                gameLocator = new WindowsLocator();

            var useDX = !linux;
            string path = null;
            bool pathProvidedViaCommandLine = false;


            FSOEnvironment.Enable3D = false;
            bool ide = false;
            bool aa = false;
            bool jit = false;
            #region User resolution parmeters

            FSOEnvironment.Args = string.Join(" ", args);

            foreach (var arg in args)
            {
                if (arg[0] == '-')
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
                                useDX = true;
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
                            case string s when s.StartsWith("path"): //The Sims path
                                path = s.Length > 4 ? s.Substring(4).Trim('"').Replace('\\', '/') + "/" : path;
                                pathProvidedViaCommandLine = true;
                                break;
                        }
                    }
                }
            }
            #endregion

            // Set FSOEnvironment.UserDir early so GlobalSettings can load correctly
            if (!linux)
            {
                FSOEnvironment.UserDir = InstallDataDir().Replace('\\', '/');
                Directory.CreateDirectory(FSOEnvironment.UserDir);
            }

            // The installation/language window appears on first start, when the installation
            // folder has moved or been deleted, or when asked for from the in-game settings.
            if (!pathProvidedViaCommandLine && !linux)
            {
                var app = new Application(Eto.Platform.Detect);
                path = GlobalSettings.Default.TS1HybridPath;
                var ready = GlobalSettings.Default.TS1InstallationConfigured && !string.IsNullOrEmpty(path)
                    && GameSetupDialog.IsGameFolder(path) && !GlobalSettings.Default.ShowLauncher;
                if (!ready)
                {
                    //suggest an installation found on this computer
                    if (string.IsNullOrEmpty(path) || !GameSetupDialog.IsGameFolder(path))
                    {
                        try
                        {
                            path = gameLocator.GetAllTheSims1Installations()
                                .Select(x => x.path.Replace('\\', '/'))
                                .OrderBy(x => GameSetupDialog.MissingPacks(x).Count)
                                .FirstOrDefault(GameSetupDialog.IsGameFolder);
                        }
                        catch (Exception) { }
                    }
                    GlobalSettings.Default.ShowLauncher = false;
                    GameSetupSelection selection;
                    using (var dialog = new GameSetupDialog(path, GlobalSettings.Default.LanguageCode))
                    {
                        selection = dialog.ShowModal();
                        dialog.Visible = false;
                    }
                    app.RunIteration();
                    if (selection == null) return;
                    path = selection.Path;
                    GlobalSettings.Default.LanguageCode = selection.LanguageCode;
                    var steam = gameLocator.GetAllTheSims1Installations()
                        .Any(x => x.type == TS1InstallationType.Steam && x.path.Replace('\\', '/').TrimEnd('/') == path.TrimEnd('/'));
                    SaveInstallationConfig(path, steam);
                }
                // For Steam installs, check that save data exists before proceeding.
                if (GlobalSettings.Default.TS1IsSteamInstall && !CheckSteamSavesExist()) return;
            }

            // If still no path (Linux or other edge case), try to detect
            if (path == null)
            {
                path = gameLocator.FindTheSims1();
            }

            useDX = MonogameLinker.Link(useDX);

            FSO.Files.ImageLoaderHelpers.BitmapFunction = BitmapReader;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            FSOEnvironment.SoftwareDepth = false;
            FSOEnvironment.UseMRT = true;

            if (path != null)
            {
                FSOEnvironment.ContentDir = "Content/";
                FSOEnvironment.GFXContentDir = "Content/" + (useDX ? "DX/" : "OGL/");
                // FSOEnvironment.UserDir already set earlier for Windows
                FSOEnvironment.Linux = false;
                FSOEnvironment.DirectX = useDX;
                FSOEnvironment.GameThread = Thread.CurrentThread;
                if (GlobalSettings.Default.LanguageCode == 0) GlobalSettings.Default.LanguageCode = 1;
                FSO.Files.Formats.IFF.Chunks.STR.DefaultLangCode = (FSO.Files.Formats.IFF.Chunks.STRLangCode)GlobalSettings.Default.LanguageCode;

                // Set runtime settings (these may have been set during first-time config or command line).
                // A path from the command line overrides the saved one.
                if (pathProvidedViaCommandLine || string.IsNullOrEmpty(GlobalSettings.Default.StartupPath))
                    GlobalSettings.Default.StartupPath = path;
                if (pathProvidedViaCommandLine || string.IsNullOrEmpty(GlobalSettings.Default.TS1HybridPath))
                    GlobalSettings.Default.TS1HybridPath = path;
                
                GlobalSettings.Default.TS1HybridEnable = true;
                FSO.Content.Content.TS1SteamInstall = GlobalSettings.Default.TS1IsSteamInstall;
                GlobalSettings.Default.ClientVersion = "0";
                GlobalSettings.Default.LightingMode = 3;
                GlobalSettings.Default.AntiAlias = aa ? 1 : 0;
                GlobalSettings.Default.ComplexShaders = true;
                GlobalSettings.Default.EnableTransitions = true;

                // Save the updated settings to config.ini
                GlobalSettings.Default.Save();

                if (ide) new FSO.IDE.VolcanicStartProxy().InitVolcanic(args);

                var assemblies = new FSO.SimAntics.JIT.Runtime.AssemblyStore();
                //var globals = new TS1.Scripts.Dummy(); //make sure scripts assembly is loaded
                if (jit) assemblies.InitAOT();
                FSO.SimAntics.Engine.VMTranslator.INSTANCE = new FSO.SimAntics.JIT.Runtime.VMAOTTranslator(assemblies);

                var start = new GameStartProxy();
                start.Start(useDX);
            }
        }

        private static System.Reflection.Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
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
                    var assemblyPath = Path.Combine(MonogameLinker.AssemblyDir, args.Name.Substring(0, name.IndexOf(',')) + ".dll");
                    var assembly = Assembly.LoadFrom(assemblyPath);
                    return assembly;
                }
            }
            catch (Exception e)
            {
                return null;
            }
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject;
            if (exception is OutOfMemoryException)
            {
                ShowErrorDialog(e.ExceptionObject.ToString(), "Out of Memory! FreeSO needs to close.", "Out of Memory! FreeSO needs to close.");
            }
            else
            {
                ShowErrorDialog(e.ExceptionObject.ToString(), "A fatal error occured! Copy this text and post it on the Github repo issue tracker!", "A fatal error occured! Screenshot this dialog and post it on the Github repo issue tracker!");
            }
        }

        /// <summary>
        /// Like MessageBox.Show, but the text can be selected and copied. Falls back to a plain MessageBox if that fails.
        /// </summary>
        private static void ShowErrorDialog(string text, string title, string fallbackTitle)
        {
            // the exception can come from any thread, and WPF needs an STA thread for its controls.
            var thread = new Thread(() =>
            {
                try
                {
                    using (var form = new System.Windows.Forms.Form())
                    {
                        var box = new System.Windows.Forms.TextBox
                        {
                            Text = text,
                            Multiline = true,
                            ReadOnly = true,
                            ScrollBars = System.Windows.Forms.ScrollBars.Both,
                            WordWrap = false,
                            Dock = System.Windows.Forms.DockStyle.Fill
                        };
                        var ok = new System.Windows.Forms.Button { Text = "OK", Dock = System.Windows.Forms.DockStyle.Bottom, Height = 32, DialogResult = System.Windows.Forms.DialogResult.OK };
                        form.Text = title;
                        form.Size = new System.Drawing.Size(760, 440);
                        form.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
                        form.TopMost = true;
                        form.AcceptButton = ok;
                        form.Controls.Add(box);
                        form.Controls.Add(ok);
                        box.Select(0, 0);
                        form.ShowDialog();
                    }
                }
                catch
                {
                    // plain message box can't be copied from, so the title shouldn't say to
                    MessageBox.Show(text, fallbackTitle);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        public static Tuple<byte[], int, int> BitmapReader(Stream str)
        {
            //SimiOS: ImageSharp first, as on the Mac (GDI+ refuses some images, such as cursors of the Steam Legacy
            //Collection); GDI+ only if ImageSharp can't read it. Both give RGBA in memory.
            var start = str.CanSeek ? str.Position : 0;
            try
            {
                using (var sharp = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(str))
                {
                    var pixels = new byte[sharp.Width * sharp.Height * 4];
                    sharp.CopyPixelDataTo(pixels);
                    return new Tuple<byte[], int, int>(pixels, sharp.Width, sharp.Height);
                }
            }
            catch (Exception)
            {
                if (!str.CanSeek) throw;
                str.Seek(start, SeekOrigin.Begin);
            }
            Bitmap image = (Bitmap)Bitmap.FromStream(str);
            try
            {
                // Fix up the Image to match the expected format
                image = (Bitmap)image.RGBToBGR();

                var data = new byte[image.Width * image.Height * 4];

                BitmapData bitmapData = image.LockBits(new System.Drawing.Rectangle(0, 0, image.Width, image.Height),
                    ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                if (bitmapData.Stride != image.Width * 4)
                    throw new NotImplementedException();
                Marshal.Copy(bitmapData.Scan0, data, 0, data.Length);
                image.UnlockBits(bitmapData);

                return new Tuple<byte[], int, int>(data, image.Width, image.Height);
            }
            finally
            {
                image.Dispose();
            }
        }

        // RGB to BGR convert Matrix
        private static float[][] rgbtobgr = new float[][]
          {
             new float[] {0, 0, 1, 0, 0},
             new float[] {0, 1, 0, 0, 0},
             new float[] {1, 0, 0, 0, 0},
             new float[] {0, 0, 0, 1, 0},
             new float[] {0, 0, 0, 0, 1}
          };


        internal static Image RGBToBGR(this Image bmp)
        {
            Image newBmp;
            if ((bmp.PixelFormat & System.Drawing.Imaging.PixelFormat.Indexed) != 0)
            {
                newBmp = new Bitmap(bmp.Width, bmp.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }
            else
            {
                // Need to clone so the call to Clear() below doesn't clear the source before trying to draw it to the target.
                newBmp = (Image)bmp.Clone();
            }

            try
            {
                System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes();
                System.Drawing.Imaging.ColorMatrix cm = new System.Drawing.Imaging.ColorMatrix(rgbtobgr);

                ia.SetColorMatrix(cm);
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(newBmp))
                {
                    g.Clear(Color.Transparent);
                    g.DrawImage(bmp, new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, System.Drawing.GraphicsUnit.Pixel, ia);
                }
            }
            finally
            {
                if (newBmp != bmp)
                {
                    bmp.Dispose();
                }
            }

            return newBmp;
        }

        /// <summary>
        /// Save installation configuration to settings
        /// </summary>
        private static void SaveInstallationConfig(string path, bool isSteam)
        {
            GlobalSettings.Default.TS1HybridPath = path;
            GlobalSettings.Default.TS1IsSteamInstall = isSteam;
            GlobalSettings.Default.TS1InstallationConfigured = true;
            GlobalSettings.Default.StartupPath = path;
            GlobalSettings.Default.Save();
        }

        /// <summary>
        /// Returns the path where the Steam Legacy Collection saves UserData, or null if it doesn't exist.
        /// The folder is only created after the user has launched the game and loaded a family at least once.
        /// </summary>
        private static string GetSteamSavesPath(string udName = "UserData")
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Saved Games", "Electronic Arts", "The Sims 25", udName
            );
        }

        /// <summary>
        /// Shows an error if the Steam saves directory doesn't exist yet.
        /// Returns true if it's safe to proceed, false if the user needs to run the Steam game first.
        /// </summary>
        private static bool CheckSteamSavesExist()
        {
            var savesPath = GetSteamSavesPath();
            if (Directory.Exists(savesPath)) return true;

            MessageBox.Show(
                "The Sims: Legacy Collection save data was not found.\n\n" +
                "Expected location:\n" + savesPath + "\n\n" +
                "This folder is only created after launching The Sims: Legacy\n" +
                "Collection via Steam and loading a family at least once.\n\n" +
                "Please do that first, then restart SimiOS.",
                "Steam Save Data Not Found",
                MessageBoxType.Error
            );
            return false;
        }
    
        /// <summary>
        /// The player's data (saves, settings, caches) lives in the install folder, in "Data" next to SimiOS.exe (the
        /// game itself is in its "lib" folder). Saves from before (Documents\SimiOS or Documents\SimiOS) move there
        /// once. If the install folder can't be written to (installed for all users in Program Files), Documents\SimiOS.
        /// </summary>
        private static string InstallDataDir()
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var fallback = Path.Combine(docs, "SimiOS") + Path.DirectorySeparatorChar;
            try
            {
                var exeDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
                var root = string.Equals(Path.GetFileName(exeDir), "lib", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(exeDir) : exeDir;
                var data = Path.Combine(root, "Data");
                Directory.CreateDirectory(data);
                var probe = Path.Combine(data, ".write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                if (!File.Exists(Path.Combine(data, "config.ini")))
                {
                    foreach (var old in new[] { Path.Combine(docs, "SimiOS") })
                    {
                        if (!Directory.Exists(old)) continue;
                        CopyFolder(old, data);
                        try { Directory.Delete(old, true); } catch (Exception) { } //(moved: copied, then the old one removed)
                        break;
                    }
                }
                return data + Path.DirectorySeparatorChar;
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        private static void CopyFolder(string from, string to)
        {
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (!File.Exists(target)) File.Copy(file, target);
            }
        }
}
#endif
}
