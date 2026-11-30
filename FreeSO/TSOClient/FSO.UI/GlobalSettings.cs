using FSO.Common;
using System;
using System.Collections.Generic;
using System.IO;

namespace FSO.Client
{
    public class GlobalSettings : IniConfig
    {
        public override string HeadingComment => "FreeSO Settings File. Properties are self explanatory.";
        private static GlobalSettings defaultInstance;

        public static GlobalSettings Default
        {
            get
            {
                if (defaultInstance == null)
                {
                    defaultInstance = new GlobalSettings(Path.Combine(FSOEnvironment.UserDir, "config.ini"));
                    if (defaultInstance.DPIScaleFactor > 4 || defaultInstance.DPIScaleFactor == 0)
                        defaultInstance.DPIScaleFactor = 1; //sanity check
                    if (defaultInstance.ChatWindowsOpacity == 0 || defaultInstance.ChatWindowsOpacity > 1)
                        defaultInstance.ChatWindowsOpacity = 1; //sanity check
                    if (defaultInstance.GameEntryUrl == "http://api.freeso.org")
                    {
                        defaultInstance.GameEntryUrl = "https://api.freeso.org";
                        defaultInstance.CitySelectorUrl = "https://api.freeso.org";
                    }

                    if (defaultInstance.ArchiveClientGUID == "")
                    {
                        defaultInstance.ArchiveClientGUID = GenerateGUID();
                    }

                    if (defaultInstance.ArchiveServerGUID == "")
                    {
                        defaultInstance.ArchiveServerGUID = GenerateGUID();
                    }
                }
                return defaultInstance;
            }
        }

        private static string GenerateGUID()
        {
            return Guid.NewGuid().ToString();
        }


        public GlobalSettings(string path) : base(path) { }

        private Dictionary<string, string> _DefaultValues = new Dictionary<string, string>()
        {
            { "ShowHints", "true"},
            { "CurrentLang", "english" },
            { "ClientVersion", "0"},
            { "DebugEnabled", "false"},
            { "ScaleUI", "false"},
            { "CityShadows", "false"},
            { "ShadowQuality", "2048"},
            { "SmoothZoom", "true"},
            { "AntiAlias", "0"},
            { "EdgeScroll", "true"},
            { "Lighting", "true"},
            { "FXVolume", "10"},
            { "MusicVolume", "10"},
            { "VoxVolume", "10"},
            { "AmbienceVolume", "1"},
            { "StartupPath", ""},
            { "DocumentsPath", ""},
            { "Windowed", "true"},
            { "GraphicsWidth", "1024"},
            { "GraphicsHeight", "768"},
            { "LastUser", ""},
            { "SkipIntro", "true"},
            { "DebugHead", "0"},
            { "DebugBody", "0"},
            { "DebugGender", "true"},
            { "DebugSkin", "0"},
            { "LanguageCode", "1"},
            { "SurroundingLotMode", "2" },
            { "AgingEnabled", "true" },
            { "HelpQuestionAsked", "false" },
            { "PieMenuThemed", "true" },
            { "AdultLifespanDays", "60" },
            { "ChildhoodDays", "20" },
            { "ElderDays", "30" },
            { "TrafficEnabled", "true" },
            { "TrafficIntervalSeconds", "12" },
            { "TrafficSound", "true" },
            { "NeighbourhoodCity", "simville" },
            { "CurrentSave", "" },
            { "WeatherMode", "auto" },
            { "UITheme", "random" }, //SimiOS: the interface's colour (random each launch, or blue, purple, red, yellow, green)
            { "WeatherIntensity", "50" },
            { "ShowLauncher", "false" },

            { "UseCustomServer", "true" },
            { "GameEntryUrl", "http://api.freeso.org" },
            { "CitySelectorUrl", "http://api.freeso.org" },

            { "TargetRefreshRate", "60" },

            { "TTSMode", "1" }, //disable/allow/force
            { "CompatState", "-1" },

            { "TS1HybridPath", "D:/Games/The Sims/" },
            { "TS1HybridEnable", "false" },
            { "TS1IsSteamInstall", "false" },
            { "TS1InstallationConfigured", "false" },

            { "Shadows3D", "false" },
            { "CitySkybox", "true" },

            { "LightingMode", "-1" },
            { "Weather", "true" },
            { "DirectionalLight3D", "true" },
            { "DPIScaleFactor", "1" },
            { "TexCompression", "0" },

            { "ChatColor", "0" }, //uint packed color. 0 means choose random
            { "ChatTTSPitch", "0" }, //-100 to 100
            { "ChatOnlyEmoji", "false" },
            { "ChatShowTimestamp", "false" },
            { "ChatSizeX", "400" },
            { "ChatSizeY", "255" },
            {"ChatLocationX", "20" },
            {"ChatLocationY", "20" },
            {"ChatDeltaScale", "8" },
            { "ChatWindowsOpacity", "0.8" },

            { "ComplexShaders", "false" },
            { "GlobalGraphicsMode", "0" }, //2d, 2d hybrid, 3d
            { "EnableTransitions", "true" },

            { "ArchiveServerGUID", "" },
            { "ArchiveClientGUID", "" },
            { "TS1FreeWill", "true" },
            { "TS1SlowNeeds", "false" },
            //SimiOS: the seasons, as in The Sims 3: Seasons (days of each, 0 = off) and the weathers
            { "SeasonSummerDays", "7" },
            { "SeasonAutumnDays", "7" },
            { "SeasonWinterDays", "7" },
            { "SeasonSpringDays", "7" },
            { "WeatherRain", "true" },
            { "WeatherSnow", "true" },
            { "WeatherHail", "true" },
            { "WeatherFog", "true" },
            { "TemperatureFahrenheit", "false" },
        };

        public override Dictionary<string, string> DefaultValues
        {
            get { return _DefaultValues; }
            set { _DefaultValues = value; }
        }

        public string CurrentLang { get; set; }
        public string ClientVersion { get; set; }
        public bool CityShadows { get; set; }
        public int ShadowQuality { get; set; }
        public bool SmoothZoom { get; set; }
        public int AntiAlias { get; set; }
        public bool EdgeScroll { get; set; }
        public bool Lighting { get; set; }
        public byte FXVolume { get; set; }
        public byte MusicVolume { get; set; }
        public byte VoxVolume { get; set; }
        public byte AmbienceVolume { get; set; }
        public string StartupPath { get; set; }
        public string DocumentsPath { get; set; }
        public bool Windowed { get; set; }
        public int GraphicsWidth { get; set; }
        public int GraphicsHeight { get; set; }
        public string LastUser { get; set; }
        public bool SkipIntro { get; set; }
        public ulong DebugHead { get; set; }
        public ulong DebugBody { get; set; }
        public bool DebugGender { get; set; }
        public int DebugSkin { get; set; }
        public byte LanguageCode { get; set; }

        public bool UseCustomServer { get; set; }
        public string GameEntryUrl { get; set; }
        public string CitySelectorUrl { get; set; }

        public int TargetRefreshRate { get; set; }
        public int TTSMode { get; set; } //disable/allow/force
        public int SurroundingLotMode { get; set; }
        /// <summary>SimiOS: Sims of the played family grow up, grow old and die of old age.</summary>
        public bool AgingEnabled { get; set; }
        /// <summary>SimiOS: TS1's "activate the help system?" question was asked once already (at the first game).</summary>
        public bool HelpQuestionAsked { get; set; }
        /// <summary>SimiOS: the pie menu's buttons in the interface's colour (or the classic dark blue).</summary>
        public bool PieMenuThemed { get; set; }
        /// <summary>SimiOS: folder of the save being played (empty: the original UserData).</summary>
        public string CurrentSave { get; set; }
        /// <summary>SimiOS: in-game days a Sim stays a child before growing up.</summary>
        public int ChildhoodDays { get; set; }
        /// <summary>SimiOS: in-game days a Sim stays an adult before growing old.</summary>
        public int AdultLifespanDays { get; set; }
        /// <summary>SimiOS: in-game days a Sim lives as an elder before dying of old age.</summary>
        public int ElderDays { get; set; }
        /// <summary>SimiOS: cars drive past on the lot's road now and then.</summary>
        public bool TrafficEnabled { get; set; }
        /// <summary>SimiOS: average real seconds (at speed 1) between passing cars.</summary>
        public int TrafficIntervalSeconds { get; set; }
        /// <summary>SimiOS: the passing cars' engines and horns.</summary>
        public bool TrafficSound { get; set; }
        /// <summary>SimiOS: map used for the open neighbourhood ("simville" or "sunrisecrater").</summary>
        public string NeighbourhoodCity { get; set; }
        /// <summary>SimiOS: "auto", "off", "rain", "storm", "snow" or "hail".</summary>
        public string WeatherMode { get; set; }
        public string UITheme { get; set; }
        /// <summary>SimiOS: 0-100, for the fixed weather modes.</summary>
        public int WeatherIntensity { get; set; }
        /// <summary>SimiOS (macOS): show the installation/language launcher on the next start.</summary>
        public bool ShowLauncher { get; set; }
        public int CompatState { get; set; }

        public string TS1HybridPath { get; set; }
        public bool TS1HybridEnable { get; set; }
        public bool TS1IsSteamInstall { get; set; }
        public bool TS1InstallationConfigured { get; set; }

        public bool Shadows3D { get; set; }
        public bool CitySkybox { get; set; }

        public int LightingMode { get; set; }

        public bool Weather { get; set; }
        public bool DirectionalLight3D { get; set; }
        public float DPIScaleFactor { get; set; }
        public int TexCompression { get; set; } //first bit on/off, second bit is user defined or auto.

        public uint ChatColor { get; set; }
        public int ChatTTSPitch { get; set; }
        public int ChatOnlyEmoji { get; set; }
        public bool ChatShowTimestamp { get; set; }
        public float ChatSizeX { get; set; }
        public float ChatSizeY { get; set; }
        public float ChatLocationX { get; set; }
        public float ChatLocationY { get; set; }
        public int ChatDeltaScale { get; set; }
        public float ChatWindowsOpacity { get; set; }

        public bool ComplexShaders { get; set; }
        public int GlobalGraphicsMode { get; set; }
        public bool EnableTransitions { get; set; }


        public string ArchiveServerGUID { get; set; }
        public string ArchiveClientGUID { get; set; }

        public bool TS1FreeWill { get; set; }
        /// <summary>SimiOS: needs drop at 2/3 of the speed (less harsh, as in the later games), see VMTS1MotiveDecay.</summary>
        public bool TS1SlowNeeds { get; set; }

        /// <summary>SimiOS: the length of each season in days (3..28), 0 when it is off (see VMSeasons).</summary>
        public int SeasonSummerDays { get; set; }
        public int SeasonAutumnDays { get; set; }
        public int SeasonWinterDays { get; set; }
        public int SeasonSpringDays { get; set; }
        /// <summary>SimiOS: the weathers that can happen (seasons on).</summary>
        public bool WeatherRain { get; set; }
        public bool WeatherSnow { get; set; }
        public bool WeatherHail { get; set; }
        public bool WeatherFog { get; set; }
        /// <summary>SimiOS: temperatures in °F instead of °C.</summary>
        public bool TemperatureFahrenheit { get; set; }

        public static int TARGET_COMPAT_STATE = 2;
    }
}
