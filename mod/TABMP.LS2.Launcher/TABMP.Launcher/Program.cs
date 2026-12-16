using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using TABMP.Net;
using TABMP.Sim;

namespace TABMP.Launcher;

/// <summary>
/// The entry point of the launcher exe ("They Are Billions Unofficial Multiplayer Mod.exe"). Normally it shows the launcher window
/// (<see cref="MainForm"/>) and then starts the game with the mod; it also runs straight from the command line
/// (--auto and the many test options), restarts the game from the in-game menu (--from-menu), and runs the
/// determinism test tools (--compare, --compare-all, --compare-coop, --hunt, --order-test, --autotest).
/// </summary>
internal static class Program
{

	[STAThread]
	/// <summary>Finds the game, tidies the mod folder, reads the config and the command line, then runs the chosen tool or the game.</summary>
	private static int Main(string[] args)
	{
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		// text: the mod folder (where this exe is). text2: the game folder.
		string text = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
		// 0.19.7: the launcher's own log, and any unhandled error logged and shown instead of a silent exit.
		LauncherLog.Init(text, args);
		AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
		{
			LauncherLog.Error("Unhandled error (the launcher stops)", e.ExceptionObject as Exception);
			try
			{
				MessageBox.Show("TABMP stopped because of an error:\n\n" + ((e.ExceptionObject as Exception)?.Message ?? e.ExceptionObject?.ToString()) + "\n\nDetails are in " + (LauncherLog.FilePath ?? "(no log could be written)") + " - please attach it to a bug report.", "TABMP", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
			catch
			{
			}
		};
		Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
		{
			LauncherLog.Error("Error in the launcher window", e.Exception);
			MessageBox.Show("TABMP hit an error:\n\n" + e.Exception.Message + "\n\nDetails are in " + (LauncherLog.FilePath ?? "(no log could be written)") + ".", "TABMP", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		};
		Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
		string fromArgs = null;
		for (int j = 0; j + 1 < args.Length; j++)
		{
			if (args[j] == "--game-dir")
			{
				fromArgs = args[j + 1];
			}
		}
		// Unattended runs (no launcher window) don't ask for the game folder.
		bool flag = args.Contains("--auto") || args.Any((string x) => x.StartsWith("--compare") || x == "--hunt" || x == "--order-test" || x == "--autotest");
		string source;
		string text2 = GameFolder.Resolve(text, fromArgs, out source);
		LauncherLog.GameFolderInfo(text2, source);
		string gameDirLogged = text2;
		if (text2 == null && !flag)
		{
			MessageBox.Show("Where is They Are Billions installed?\n\nTABMP couldn't find the game by itself. In the next window, pick the folder the game is installed in (the one with TheyAreBillions.exe). The TABMP files can stay where they are.", "TABMP - game folder", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			text2 = GameFolder.Browse(null, null, "Pick the They Are Billions folder (the one with TheyAreBillions.exe)");
			if (text2 != null)
			{
				GameFolder.Save(text, text2);
			}
		}
		if (text2 == null)
		{
			LauncherLog.Error("No game folder - stopping");
			MessageBox.Show("Couldn't find They Are Billions (TheyAreBillions.exe).\n\nStart \"" + TABMP.ModInfo.LauncherExe + "\" and pick the game folder, or pass --game-dir \"<the game folder>\".", "TABMP", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return 1;
		}
		try
		{
			// Old versions made "Logs": rename it to "logs" (in two steps, since Windows ignores a change of case alone).
			DirectoryInfo directoryInfo = new DirectoryInfo(text).GetDirectories().FirstOrDefault((DirectoryInfo d) => d.Name == "Logs");
			if (directoryInfo != null)
			{
				string text3 = Path.Combine(text, "logs-renaming");
				directoryInfo.MoveTo(text3);
				Directory.Move(text3, Path.Combine(text, "logs"));
			}
		}
		catch
		{
		}
		try
		{
			// Files that older versions kept in the logs folder move back to the mod folder, and loose logs move into it.
			string[] array = new string[2] { "TABMP_seeds.txt", "TABMP_gameinfo.txt" };
			foreach (string text4 in array)
			{
				try
				{
					string text5 = LogDir.File(text, text4);
					string text6 = Path.Combine(text, text4);
					if (File.Exists(text5) && !File.Exists(text6))
					{
						File.Move(text5, text6);
					}
				}
				catch
				{
				}
			}
			array = new string[9] { "TABMP_*.log", "TABMPL2_*.log", "TABMPL2_*.txt", "ZXLog_*.txt", "TABMP_compare.txt", "TABMP_hunt.txt", "TABMP_coop_compare.txt", "TABMP_autotest.txt", "TABMP_crash.txt" };
			foreach (string searchPattern in array)
			{
				string[] files = Directory.GetFiles(text, searchPattern);
				foreach (string text7 in files)
				{
					string fileName = Path.GetFileName(text7);
					try
					{
						string text8 = LogDir.File(text, fileName);
						if (File.Exists(text8))
						{
							File.Delete(text8);
						}
						File.Move(text7, text8);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
		// Settings files from before the rename (TABMP_LS2*.ini) are copied to the new names once.
		(string, string)[] array2 = new(string, string)[2]
		{
			("TABMP_LS2.ini", "TABMP.ini"),
			("TABMP_LS2_launcher.ini", "TABMP_launcher.ini")
		};
		for (int k = 0; k < array2.Length; k++)
		{
			var (path, path2) = array2[k];
			try
			{
				string text9 = Path.Combine(text, path);
				string text10 = Path.Combine(text, path2);
				if (File.Exists(text9) && !File.Exists(text10))
				{
					File.Copy(text9, text10);
				}
			}
			catch
			{
			}
		}
		string text11 = Config.DefaultPath(text);
		Config config = Config.Load(text11);
		// --auto: the command line alone decides the test settings; the ones saved by the launcher are reset to their defaults.
		if (args.Any((string x) => x.Equals("--auto", StringComparison.OrdinalIgnoreCase)))
		{
			Config config2 = new Config();
			config.Mode = config2.Mode;
			config.Recording = config2.Recording;
			config.Instance = config2.Instance;
			config.QuickStart = config2.QuickStart;
			config.QuickTechs = config2.QuickTechs;
			config.Verbose = config2.Verbose;
			config.Fields = config2.Fields;
			config.FieldsPlayer = config2.FieldsPlayer;
			config.FieldsActive = config2.FieldsActive;
			config.FieldsEvery = config2.FieldsEvery;
			config.Lean = config2.Lean;
			config.DetailFrom = config2.DetailFrom;
			config.DetailTo = config2.DetailTo;
			config.TicksPerFrame = config2.TicksPerFrame;
			config.FramesPerTick = config2.FramesPerTick;
			config.DrawTrace = config2.DrawTrace;
			config.Watch = config2.Watch;
			config.Profile = config2.Profile;
			config.FastPaths = config2.FastPaths;
			config.EndTest = config2.EndTest;
			config.Diagnostics = true;
			config.HarmonyEngine = config2.HarmonyEngine;
			config.CameraJitter = config2.CameraJitter;
			config.CameraFollow = config2.CameraFollow;
			config.Affinity = config2.Affinity;
			config.Players = config2.Players;
			config.AutoResync = config2.AutoResync;
			config.OrderMarkers = config2.OrderMarkers;
			config.Fast = config2.Fast;
			config.QuitAtEnd = config2.QuitAtEnd;
			config.ResultDialog = config2.ResultDialog;
			config.WindowPos = config2.WindowPos;
			config.SeamlessReload = config2.SeamlessReload;
			config.Password = config2.Password;
			config.Upnp = config2.Upnp;
			config.SaveFilter = config2.SaveFilter;
			config.HostGame = config2.HostGame;
			config.HostSave = config2.HostSave;
			config.NewSeed = config2.NewSeed;
			config.NewGameName = config2.NewGameName;
			config.NewTheme = config2.NewTheme;
			config.NewDuration = config2.NewDuration;
			config.NewPopulation = config2.NewPopulation;
			config.MapScale = config2.MapScale;
			config.ZombieSpread = config2.ZombieSpread;
			config.ZombieTypes = config2.ZombieTypes;
			config.ZombieExtras = config2.ZombieExtras;
		}
		bool flag2 = false;
		string text12 = null;
		string text13 = null;
		string text14 = null;
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		int i;
		// The command line: flag2 = run without the launcher window; text12 = a compare tool to run; text13 = its
		// recording; text14 = the --from-menu action, with its options in dictionary.
		for (i = 0; i < args.Length; i++)
		{
			string text15 = args[i].ToLowerInvariant();
			switch (text15)
			{
			case "--rebuilt":
				config.Engine = "rebuilt";
				break;
			case "--original":
				config.Engine = "original";
				break;
			case "--woven":
				config.Engine = "woven";
				break;
			case "--engine":
				config.Engine = Config.NormEngine(next());
				break;
			case "--instance":
				config.Instance = next();
				break;
			case "--auto":
				flag2 = true;
				break;
			case "--from-menu":
				text14 = next().ToLowerInvariant();
				break;
			case "--duration":
			case "--theme":
			case "--target":
			case "--save":
			case "--menu-name":
			case "--population":
				dictionary[text15] = next();
				break;
			case "--menu":
				config.Mode = Mode.Menu;
				break;
			case "--menu-restart":
				config.MenuLive = false;
				break;
			case "--game-dir":
				next();
				break;
			case "--smoke":
				config.Mode = Mode.Off;
				break;
			case "--record":
				config.Mode = Mode.Record;
				break;
			case "--replay":
				config.Mode = Mode.Replay;
				config.Recording = optional();
				if (config.Recording == "")
				{
					config.Recording = "latest";
				}
				break;
			case "--verbose":
				config.Verbose = true;
				break;
			case "--camera-jitter":
				double.TryParse(next(), NumberStyles.Float, CultureInfo.InvariantCulture, out config.CameraJitter);
				break;
			case "--affinity":
				long.TryParse(next().Replace("0x", ""), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out config.Affinity);
				break;
			case "--window":
				config.Window = next();
				break;
			case "--monitor":
				int.TryParse(next(), out config.Monitor);
				break;
			case "--slow":
				config.Fast = false;
				break;
			case "--no-quit":
				config.QuitAtEnd = false;
				break;
			case "--unattended":
				config.ResultDialog = false;
				break;
			case "--no-grid-fix":
				config.GridFix = false;
				break;
			case "--frame-stats":
				config.TickStats = false;
				config.TickStatsForced = true;
				break;
			case "--no-between-flush":
				config.BetweenFlush = false;
				config.BetweenFlushForced = true;
				break;
			case "--fields":
				config.Fields = true;
				config.Verbose = true;
				break;
			case "--fields-player":
				config.Fields = true;
				config.FieldsPlayer = true;
				config.Verbose = true;
				break;
			case "--fields-active":
				config.Fields = true;
				config.FieldsPlayer = true;
				config.FieldsActive = true;
				config.Verbose = true;
				break;
			case "--detail-window":
				long.TryParse(next(), out config.DetailFrom);
				long.TryParse(next(), out config.DetailTo);
				break;
			case "--ticks-per-frame":
				int.TryParse(next(), out config.TicksPerFrame);
				break;
			case "--quick-start":
				config.QuickStart = true;
				break;
			case "--no-quick-techs":
				config.QuickTechs = false;
				break;
			case "--quick-start-no-research":
				config.QuickStart = true;
				config.QuickTechs = false;
				break;
			case "--harmony-engine":
				config.HarmonyEngine = true;
				break;
			case "--fields-every":
				int.TryParse(next(), out config.FieldsEvery);
				if (config.FieldsEvery > 1)
				{
					config.Lean = true;
				}
				break;
			case "--frames-per-tick":
				int.TryParse(next(), out config.FramesPerTick);
				break;
			case "--preload":
				int.TryParse(next(), out config.Preload);
				break;
			case "--update-order":
				config.UpdateOrder = (next() ?? "").ToLowerInvariant();
				break;
			case "--order-free":
				config.OrderFree = true;
				break;
			case "--multicore":
				config.MultiCore = true;
				break;
			case "--no-smooth":
				config.Smooth = false;
				break;
			case "--smooth":
				config.Smooth = true;
				break;
			case "--uneven-physics":
				config.EvenPhysics = false;
				break;
			case "--test-desync":
				config.TestDesync = int.Parse(next());
				break;
			case "--no-resync-resume":
				config.ResyncResume = false;
				break;
			case "--serial-capture":
				config.ParallelCapture = false;
				break;
			case "--no-seamless-reload":
				config.SeamlessReload = false;
				break;
			case "--no-repair":
				config.Repair = false;
				break;
			case "--no-body-fix":
				config.BodyFix = false;
				break;
			case "--no-intro-skip":
				config.SkipIntro = false;
				break;
			case "--no-repair-neighbours":
				config.RepairNeighbours = false;
				break;
			case "--no-reserve-load-ids":
				config.ReserveLoadIds = false;
				break;
			case "--no-restore-generators":
				config.RestoreGenerators = false;
				break;
			case "--no-crop-fix":
				config.CropFix = false;
				break;
			case "--no-behaviour-table":
				config.BehaviourTable = false;
				break;
			case "--no-energy-preview":
				config.EnergyPreview = false;
				break;
			case "--no-colony-clock-fix":
				config.ColonyClockFix = false;
				break;
			case "--no-cc-supply-fix":
				config.CCSupplyFix = false;
				break;
			case "--no-map-tidy":
				config.MapTidy = false;
				break;
			case "--no-own-hud":
				config.OwnHud = false;
				break;
			case "--no-steam-physics-path":
				config.SteamPhysicsPath = false;
				break;
			case "--crossplay":
				config.CrossPlay = true;
				break;
			case "--no-crossplay":
				config.CrossPlay = false;
				break;
			case "--bot":
				config.Bot = true;
				break;
			case "--no-async-physics":
				config.AsyncPhysics = false;
				break;
			case "--smooth-delay":
				double.TryParse(next(), NumberStyles.Float, CultureInfo.InvariantCulture, out config.SmoothDelay);
				config.SmoothDelay = Math.Max(-1.0, Math.Min(83.0, config.SmoothDelay));
				break;
			case "--map-scale":
				double.TryParse(next(), NumberStyles.Float, CultureInfo.InvariantCulture, out config.MapScale);
				config.MapScale = Math.Max(SeedBook.MinMapScale, Math.Min(SeedBook.MaxMapScale, Math.Round(config.MapScale * 4.0) / 4.0));
				break;
			case "--zombie-spread":
			{
				string zs = next().ToLowerInvariant();
				config.ZombieSpread = ((zs == "even") ? 1 : ((zs == "vanilla") ? 2 : 0));
				break;
			}
			case "--even-starts":
				config.EvenStarts = true;
				break;
			case "--small-quiet-zones":
				config.SmallQuietZones = true;
				break;
			case "--no-colony-extras":
				config.ColonyExtras = false;
				break;
			case "--band-density":
				double.TryParse(next(), NumberStyles.Float, CultureInfo.InvariantCulture, out config.BandDensity);
				config.BandDensity = Math.Max(0.0, Math.Min(4.0, config.BandDensity));
				break;
			case "--colonies":
				int.TryParse(next(), out config.Colonies);
				config.Colonies = Math.Max(1, Math.Min(2, config.Colonies));
				break;
			case "--show-full-map":
				config.ShowFullMap = true;
				break;
			case "--no-fog":
				config.NoFog = true;
				break;
			case "--quit-after-map":
				config.QuitAfterMap = true;
				break;
			case "--zombie-types":
				config.ZombieTypes = ((next().ToLowerInvariant() == "vanilla") ? 1 : 0);
				break;
			case "--zombie-extras":
				config.ZombieExtras = ((next().ToLowerInvariant() == "vanilla") ? 1 : 0);
				break;
			case "--bot-interval":
				double.TryParse(next(), NumberStyles.Float, CultureInfo.InvariantCulture, out config.BotInterval);
				break;
			case "--bot-minutes":
				double.TryParse(next(), NumberStyles.Float, CultureInfo.InvariantCulture, out config.BotMinutes);
				break;
			case "--bot-seed":
				int.TryParse(next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out config.BotSeed);
				break;
			case "--no-instant-feedback":
				config.InstantFeedback = false;
				break;
			case "--no-multicore":
				config.MultiCore = false;
				break;
			case "--threads":
				int.TryParse(next(), out config.Parallel);
				break;
			case "--tiles":
			{
				string[] array3 = (next() ?? "").ToLowerInvariant().Split('x');
				if (array3.Length == 2 && int.TryParse(array3[0], out var result5) && int.TryParse(array3[1], out var result6))
				{
					config.TileCells = result5;
					config.TileColours = result6;
				}
				if (string.IsNullOrEmpty(config.UpdateOrder))
				{
					config.UpdateOrder = "tiles";
				}
				break;
			}
			case "--parallel":
			{
				string s = optional();
				config.Parallel = ((int.TryParse(s, out var result4) && result4 > 0) ? result4 : Math.Max(2, Environment.ProcessorCount - 2));
				if (string.IsNullOrEmpty(config.UpdateOrder))
				{
					config.UpdateOrder = "tiles";
				}
				break;
			}
			case "--overlap":
				config.SerializeTicks = false;
				break;
			case "--serialize-ticks":
				config.SerializeTicks = true;
				break;
			case "--draw-trace":
				config.DrawTrace = true;
				break;
			case "--window-pos":
				config.WindowPos = next();
				break;
			case "--host":
			{
				config.Mode = Mode.Host;
				string text17 = optional();
				if (text17 != "")
				{
					int.TryParse(text17, out config.Port);
				}
				break;
			}
			case "--join":
			{
				config.Mode = Mode.Join;
				string text16 = optional();
				if (text16 != "")
				{
					int num2 = text16.LastIndexOf(':');
					if (num2 > 0 && int.TryParse(text16.Substring(num2 + 1), out var result3))
					{
						config.Port = result3;
						text16 = text16.Substring(0, num2);
					}
					config.JoinAddress = text16;
				}
				break;
			}
			case "--port":
				int.TryParse(next(), out config.Port);
				break;
			case "--watch":
				config.Watch = true;
				break;
			case "--profile":
				config.Profile = true;
				break;
			case "--end-test":
				config.EndTest = true;
				break;
			case "--no-auto-resync":
				config.AutoResync = false;
				break;
			case "--no-order-markers":
				config.OrderMarkers = false;
				break;
			case "--players":
				int.TryParse(next(), out config.Players);
				config.Players = Math.Max(2, Math.Min(8, config.Players));
				break;
			case "--no-fast-paths":
				config.FastPaths = false;
				break;
			case "--menu-reload":
				config.SeamlessReload = false;
				break;
			case "--new-game":
				config.HostGame = "new";
				break;
			case "--password":
				config.Password = next();
				break;
			case "--upnp":
				config.Upnp = true;
				break;
			case "--no-save-filter":
				config.SaveFilter = false;
				break;
			case "--load-save":
				config.HostGame = "load";
				config.HostSave = next();
				break;
			case "--game-name":
				config.NewGameName = next();
				break;
			case "--map":
				int.TryParse(next(), out config.NewTheme);
				break;
			case "--days":
			{
				int.TryParse(next(), out var result2);
				config.NewDuration = ((result2 >= 140) ? 1.5f : ((result2 >= 110) ? 1.2f : ((result2 >= 90) ? 1f : 0.8f)));
				break;
			}
			case "--infected":
			{
				string v = next();
				int result;
				int num = (int.TryParse(v, out result) ? result : Array.FindIndex(SeedBook.PopulationNames, (string x) => x.Replace(" ", "").Equals(v.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)));
				config.NewPopulation = SeedBook.Populations[Math.Max(0, Math.Min(5, (num < 0) ? 3 : num))];
				break;
			}
			case "--seed":
				config.NewSeed = next();
				break;
			case "--no-draw-trace":
				config.DrawTrace = false;
				break;
			case "--reference":
				config.Reference = next();
				break;
			case "--same-process":
				config.TwoProcess = false;
				break;
			case "--two-process":
				config.TwoProcess = true;
				break;
			case "--continue":
				config.Continue = next();
				config.Mode = Mode.Record;
				break;
			case "--no-stop":
				config.NoStop = true;
				break;
			case "--live-input":
				config.LiveInput = true;
				break;
			case "--max-ticks":
				long.TryParse(next(), out config.MaxTicks);
				break;
			case "--runs":
				int.TryParse(next(), out config.AutoRuns);
				break;
			case "--autotest":
				text12 = "autotest";
				text13 = optional();
				if (text13 == "")
				{
					text13 = "latest";
				}
				break;
			case "--keep-pools":
				config.ClearPools = false;
				config.ClearPoolsForced = true;
				break;
			case "--clear-pools":
				config.ClearPools = true;
				config.ClearPoolsForced = true;
				break;
			case "--camera-base":
				config.CameraFollow = false;
				break;
			case "--delay":
				int.TryParse(next(), out config.InputDelay);
				config.AutoDelay = false;
				break;
			case "--auto-delay":
				config.AutoDelay = true;
				break;
			case "--compare":
				text12 = next();
				text13 = next();
				break;
			case "--compare-all":
				text12 = "*";
				text13 = optional();
				if (text13 == "")
				{
					text13 = "latest";
				}
				break;
			case "--hunt":
				text12 = "hunt";
				text13 = optional();
				if (text13 == "")
				{
					text13 = "latest";
				}
				break;
			case "--order-test":
				text12 = "ordertest";
				text13 = optional();
				if (text13 == "")
				{
					text13 = "latest";
				}
				break;
			case "--compare-coop":
				text12 = "coop";
				break;
			}
		}
		// A test tool, or (null) the game.
		switch (text12)
		{
		case "hunt":
			return Hunt(text, text13);
		case "ordertest":
			return OrderTest(text, text13);
		case "coop":
			return CompareCoop(text);
		case "autotest":
			return AutoTest(text, text13, Math.Max(1, config.AutoRuns), (config.MaxTicks > 0) ? config.MaxTicks : 6000);
		case "*":
			return CompareAll(text, text13);
		default:
			return Compare(text, text12, text13);
		case null:
			// Restarted from the in-game Multiplayer menu: host / join / load as chosen there, without the launcher window.
			if (text14 != null && text14 != "launcher" && !flag2)
			{
				int num3 = FromMenu(text2, text, text11, config, text14, dictionary);
				if (num3 >= 0)
				{
					return num3;
				}
			}
			// Only --menu options: start the game in the menu mode (the in-game Multiplayer menu) without the launcher.
			if (config.Mode == Mode.Menu && !flag2 && text14 == null && args.All((string x) => x.StartsWith("--menu", StringComparison.OrdinalIgnoreCase)))
			{
				LauncherSettings s2 = LauncherSettings.Load(Path.Combine(text, "TABMP_launcher.ini"));
				MainForm.ApplyMenu(config, s2);
				config.ModDir = text;
				return RunGame(text2, text, config);
			}
			if (!flag2)
			{
				// An invite link on the command line (e.g. opened from a tabmp:// link) is filled into the Join page.
				MainForm.PendingInvite = args.Select(Invite.Find).FirstOrDefault((Invite x) => x != null);
				LauncherLog.Info("Showing the launcher window");
				using (MainForm mainForm = new MainForm(config, text, text2))
				{
					if (mainForm.ShowDialog() != DialogResult.OK || mainForm.Result == null)
					{
						LauncherLog.Info("The launcher window was closed without starting the game");
						return 0;
					}
					config = mainForm.Result;
					text2 = mainForm.GameDir;
				}
				LauncherLog.Info("Start chosen in the launcher window: " + config.Describe());
				if (text2 != null && !string.Equals(text2, gameDirLogged, StringComparison.OrdinalIgnoreCase))
				{
					LauncherLog.GameFolderInfo(text2, "the launcher window");
				}
				try
				{
					config.Save(text11);
				}
				catch
				{
				}
			}
			config.ModDir = text;
			return RunGame(text2, text, config);
		}
		string next()
		{
			if (i + 1 >= args.Length)
			{
				return "";
			}
			return args[++i];
		}
		string optional()
		{
			if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
			{
				return "";
			}
			return args[++i];
		}
	}

	/// <summary>
	/// --autotest: replays a recording once as the reference, then <paramref name="runsN"/> pairs of slow replays with
	/// live input (overlapping ticks / waiting ticks), each compared with the reference. Writes TABMP_autotest.txt.
	/// </summary>
	private static int AutoTest(string modDir, string recArg, int runsN, long maxTicks)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(modDir, "runs"));
		DirectoryInfo rec = ((recArg == "latest") ? (from d in directoryInfo.GetDirectories("rec-*")
			orderby d.Name descending
			select d).FirstOrDefault() : new DirectoryInfo(Directory.Exists(recArg) ? recArg : Path.Combine(directoryInfo.FullName, recArg)));
		if (rec == null || !rec.Exists)
		{
			MessageBox.Show("Recording not found: " + recArg, "TABMP - autotest");
			return 1;
		}
		StringBuilder log = new StringBuilder();
		string outFile = LogDir.File(modDir, "TABMP_autotest.txt");
		Note($"Autotest on {rec.Name}: {runsN} pair(s) of live-input replays, ticks 0..{maxTicks - 1} ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
		(long, string, DirectoryInfo) tuple = Run("autoref", "--ticks-per-frame 4 --no-stop");
		if (tuple.Item3 == null)
		{
			Note("The reference replay failed - stopping.");
			MessageBox.Show(log.ToString(), "TABMP - autotest");
			return 1;
		}
		Note((tuple.Item1 >= 0) ? $"  (the reference left the recording at tick {tuple.Item1}, as plain replays do; the live runs are compared with the reference)" : "  (the reference matches the recording)");
		List<long> list = new List<long>();
		List<long> list2 = new List<long>();
		for (int i = 1; i <= runsN; i++)
		{
			list.Add(Run($"auto{i}overlap", "--slow --live-input --overlap --window 1280x720 --reference \"" + tuple.Item3.FullName + "\"").diverged);
			list2.Add(Run($"auto{i}waits", "--slow --live-input --serialize-ticks --window 1280x720 --reference \"" + tuple.Item3.FullName + "\"").diverged);
		}
		Note("");
		Note("SUMMARY");
		Note("  ticks overlap the interface (--overlap):  " + Sum(list));
		Note("  frame waits for each tick (0.3.9 default): " + Sum(list2));
		Note($"  finished {DateTime.Now:HH:mm:ss}; full text in {outFile}");
		MessageBox.Show(log.ToString(), "TABMP - autotest", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		return 0;
		void Note(string m)
		{
			log.AppendLine(m);
			try
			{
				File.WriteAllText(outFile, log.ToString());
			}
			catch
			{
			}
		}
		(long diverged, string result, DirectoryInfo dir) Run(string instance, string extra)
		{
			DateTime started = DateTime.Now;
			string arguments = $"--replay \"{rec.FullName}\" --unattended --auto --instance {instance} --max-ticks {maxTicks} {extra}";
			Note($"  {started:HH:mm:ss} running {instance}: {extra}");
			try
			{
				using Process process = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, arguments)
				{
					UseShellExecute = false
				});
				process.WaitForExit();
			}
			catch (Exception ex)
			{
				Note("    failed to start: " + ex.Message);
				return (diverged: -2L, result: "failed", dir: null);
			}
			DirectoryInfo directoryInfo2 = (from d in rec.GetDirectories("replay-*")
				where d.Name.EndsWith("-" + instance) && d.CreationTime >= started.AddSeconds(-5.0)
				orderby d.Name descending
				select d).FirstOrDefault();
			string text = ((directoryInfo2 == null) ? null : Path.Combine(directoryInfo2.FullName, "report.txt"));
			if (text == null || !File.Exists(text))
			{
				Note("    no report (the game closed early?)");
				return (diverged: -2L, result: "no report", dir: directoryInfo2);
			}
			string text2 = File.ReadLines(text).FirstOrDefault() ?? "";
			string text3 = File.ReadLines(text).FirstOrDefault((string l) => l.Contains("live input:"))?.Trim() ?? "";
			Note($"    {(DateTime.Now - started).TotalMinutes:0.0} min: {text2}" + ((text3.Length > 0) ? ("\n      " + text3) : ""));
			Match match = Regex.Match(text2, "DIVERGED at tick (\\d+)");
			return (diverged: match.Success ? long.Parse(match.Groups[1].Value) : (-1), result: text2, dir: directoryInfo2);
		}
		static string Sum(List<long> l)
		{
			return $"{l.Count((long x) => x >= 0)} of {l.Count} left the reference" + (l.Any((long x) => x >= 0) ? (" (at ticks " + string.Join(", ", l.Where((long x) => x >= 0)) + ")") : "") + (l.Any((long x) => x == -2) ? $", {l.Count((long x) => x == -2)} didn't finish" : "");
		}
	}

	/// <summary>--order-test: replays a recording with the multi-core (tiles) update on 1 thread, then on 2, 4, 8 and all threads, comparing each with the first.</summary>
	private static int OrderTest(string modDir, string recArg)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(modDir, "runs"));
		DirectoryInfo rec = ((recArg == "latest") ? (from d in directoryInfo.GetDirectories("rec-*")
			orderby d.Name descending
			select d).FirstOrDefault() : new DirectoryInfo(Directory.Exists(recArg) ? recArg : Path.Combine(directoryInfo.FullName, recArg)));
		if (rec == null || !rec.Exists)
		{
			MessageBox.Show("Recording not found: " + recArg, "TABMP - order test");
			return 1;
		}
		StringBuilder log = new StringBuilder();
		Note($"Order test on {rec.Name} ({DateTime.Now:HH:mm:ss})");
		Run("ofbase", "--update-order tiles --parallel 1 --no-stop");
		(string, string)[] array = new(string, string)[4]
		{
			("ofpar2", "--parallel 2"),
			("ofpar4", "--parallel 4"),
			("ofpar8", "--parallel 8"),
			("ofparall2", "--parallel --profile")
		};
		string[] array2 = array.Select(((string, string) o) => Run(o.Item1, o.Item2 + " --reference ofbase")).ToArray();
		bool flag = array2.All((string r) => r.StartsWith("RESULT: MATCH"));
		try
		{
			DirectoryInfo directoryInfo2 = (from d in rec.GetDirectories("replay-*-ofparall2")
				orderby d.Name descending
				select d).FirstOrDefault();
			string text = ((directoryInfo2 == null) ? null : Path.Combine(directoryInfo2.FullName, "profile.txt"));
			if (text != null && File.Exists(text))
			{
				Note("  profile of the last run (ms per tick):");
				foreach (string item in File.ReadLines(text).Skip(1).TakeWhile((string l) => !l.StartsWith("  (phase")))
				{
					if (item.Trim() != "")
					{
						Note("    " + item.Trim());
					}
				}
			}
		}
		catch
		{
		}
		HashSet<long> hashSet = new HashSet<long>();
		for (int i = 0; i < array.Length; i++)
		{
			if (hashSet.Count >= 2)
			{
				break;
			}
			Match match = Regex.Match(array2[i], "DIVERGED at tick (\\d+)");
			if (!match.Success)
			{
				continue;
			}
			long num = long.Parse(match.Groups[1].Value);
			if (!hashSet.Add(num))
			{
				continue;
			}
			string text2 = $"--fields-active --draw-trace --detail-window {Math.Max(0L, num - 40)} {num + 2} --max-ticks {num + 4} --no-stop";
			string text3 = "d" + num;
			Run("ofbase" + text3, text2 + " --update-order tiles --parallel 1");
			Run(array[i].Item1 + text3, text2 + " " + array[i].Item2 + " --reference ofbase" + text3);
			try
			{
				DirectoryInfo directoryInfo3 = (from d in rec.GetDirectories("replay-*-ofbase" + text3)
					orderby d.Name descending
					select d).First();
				DirectoryInfo directoryInfo4 = (from d in rec.GetDirectories("replay-*-" + array[i].Item1 + text3)
					orderby d.Name descending
					select d).First();
				long firstDiff;
				long common;
				string text4 = RunFiles.Compare(directoryInfo3.FullName, directoryInfo4.FullName, out firstDiff, out common);
				try
				{
					text4 += DrawCompare.Compare(directoryInfo3.FullName, directoryInfo4.FullName, "tiles", array[i].Item1, firstDiff, (firstDiff >= 0) ? MovedIds(directoryInfo3.FullName, directoryInfo4.FullName, firstDiff) : null);
				}
				catch (Exception ex)
				{
					text4 = text4 + "\n(draw compare failed: " + ex.Message + ")";
				}
				File.WriteAllText(LogDir.File(modDir, $"TABMP_ordertest_{array[i].Item1}_{num}.txt"), text4);
				Note($"  detail of {array[i].Item1} around tick {num}: logs\\TABMP_ordertest_{array[i].Item1}_{num}.txt");
			}
			catch (Exception ex2)
			{
				Note("  detail compare failed: " + ex2.Message);
			}
		}
		Note(flag ? "ALL MATCH: the parallel tile updates give the same game as one thread." : "Some run diverged from the one-thread tile run: see the reports of the replays above.");
		MessageBox.Show(log.ToString(), "TABMP - order test");
		if (!flag)
		{
			return 2;
		}
		return 0;
		void Note(string m)
		{
			log.AppendLine(m);
			try
			{
				File.WriteAllText(LogDir.File(modDir, "TABMP_ordertest.txt"), log.ToString());
			}
			catch
			{
			}
		}
		string Run(string instance, string extra)
		{
			DateTime started = DateTime.Now;
			string arguments = "--replay \"" + rec.FullName + "\" --unattended --auto --instance " + instance + " " + extra;
			Note("  running " + instance + ": " + extra);
			try
			{
				using Process process = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, arguments)
				{
					UseShellExecute = false
				});
				process.WaitForExit();
			}
			catch (Exception ex3)
			{
				Note("    failed to start: " + ex3.Message);
				return "failed";
			}
			DirectoryInfo directoryInfo5 = (from d in rec.GetDirectories("replay-*")
				where d.Name.EndsWith("-" + instance) && d.CreationTime >= started.AddSeconds(-5.0)
				orderby d.Name descending
				select d).FirstOrDefault();
			string text5 = ((directoryInfo5 == null) ? null : Path.Combine(directoryInfo5.FullName, "report.txt"));
			if (text5 == null || !File.Exists(text5))
			{
				Note("    no report (the game closed early?)");
				return "no report";
			}
			string text6 = File.ReadLines(text5).FirstOrDefault() ?? "";
			string text7 = File.ReadLines(text5).FirstOrDefault((string l) => l.TrimStart().StartsWith("ran ")) ?? "";
			Note($"    {(DateTime.Now - started).TotalMinutes:0.0} min: {text6}   [{directoryInfo5.Name}]" + ((text7 != "") ? ("\n      " + text7.Trim()) : ""));
			return text6;
		}
	}

	/// <summary>--hunt: replays a recording in several ways (fast, with random camera moves and one core, with a preload) to see which conditions make a replay diverge.</summary>
	private static int Hunt(string modDir, string recArg)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(modDir, "runs"));
		DirectoryInfo rec = ((recArg == "latest") ? (from d in directoryInfo.GetDirectories("rec-*")
			orderby d.Name descending
			select d).FirstOrDefault() : new DirectoryInfo(Directory.Exists(recArg) ? recArg : Path.Combine(directoryInfo.FullName, recArg)));
		if (rec == null || !rec.Exists)
		{
			MessageBox.Show("Recording not found: " + recArg, "TABMP - hunt");
			return 1;
		}
		StringBuilder log = new StringBuilder();
		Note($"Hunt on {rec.Name} ({DateTime.Now:HH:mm:ss})");
		string text = (DrawReader.Exists(rec.FullName) ? " --draw-trace" : "");
		(long, string) tuple = Run("huntfast", "--ticks-per-frame 4" + text);
		(long, string) tuple2 = Run("huntjitter", "--ticks-per-frame 4 --camera-jitter 3 --affinity 1 --window 1280x720" + text);
		(long, string) tuple3 = Run("huntpreload", "--ticks-per-frame 4 --preload 1" + text);
		if (tuple.Item1 != tuple3.Item1)
		{
			Note("  NOTE: the replay that loaded a level first " + ((tuple3.Item1 < 0) ? "MATCHED the recording" : ("left the recording at tick " + tuple3.Item1)) + ", the fast one " + ((tuple.Item1 < 0) ? "matched" : ("at tick " + tuple.Item1)) + ": what the process did before the start load reaches the simulation");
		}
		long num = new long[2] { tuple.Item1, tuple2.Item1 }.Where((long x) => x >= 0).DefaultIfEmpty(-1L).Min();
		if (num < 0)
		{
			Note("Both quick replays match the recording to the end." + ((tuple.Item1 == -2 || tuple2.Item1 == -2) ? " (one run didn't finish: see above)" : ""));
			if (text != "")
			{
				long num2 = -1L;
				string[] array = new string[3] { "huntfast", "huntjitter", "huntpreload" };
				foreach (string inst in array)
				{
					DirectoryInfo directoryInfo2 = (from x in rec.GetDirectories("replay-*")
						where x.Name.EndsWith("-" + inst)
						orderby x.Name descending
						select x).FirstOrDefault();
					if (directoryInfo2 == null)
					{
						continue;
					}
					long num3 = DrawCompare.FirstDiff(rec.FullName, directoryInfo2.FullName);
					if (num3 >= 0)
					{
						Note($"  random draws of the {inst} replay first differ from the recording at tick {num3} (state still equal)");
						if (num2 < 0 || num3 < num2)
						{
							num2 = num3;
						}
					}
				}
				if (num2 >= 0)
				{
					string text2 = $"--ticks-per-frame 4 --fields-player --detail-window {Math.Max(0L, num2 - 5)} {num2 + 25}" + text;
					Run("huntdetail", text2);
					Run("huntdetailjitter", text2 + " --camera-jitter 3 --affinity 1 --window 1280x720");
				}
			}
		}
		else
		{
			Note($"First divergence at tick {num}" + ((tuple.Item1 >= 0 && tuple2.Item1 >= 0 && tuple.Item1 != tuple2.Item1) ? $" (fast {tuple.Item1}, jitter {tuple2.Item1})" : ""));
			long num4 = Math.Max(0L, num - 150);
			long num5 = num + 30;
			string value;
			string arg = ((RunFiles.ReadHeader(rec.FullName).TryGetValue("mode", out value) ? value : "").Contains("activefields") ? "--fields-active" : "--fields-player");
			string text3 = $"--ticks-per-frame 4 {arg} --detail-window {num4} {num5}" + text;
			Run("huntdetail", text3);
			Run("huntdetailjitter", text3 + " --camera-jitter 3 --affinity 1 --window 1280x720");
		}
		Note("");
		int result = CompareAll(modDir, rec.FullName, quiet: true);
		string text4 = log.ToString();
		try
		{
			text4 = text4 + "\n" + File.ReadAllText(LogDir.File(modDir, "TABMP_compare.txt"));
			File.WriteAllText(LogDir.File(modDir, "TABMP_hunt.txt"), text4);
		}
		catch
		{
		}
		int num6 = text4.IndexOf("Details:");
		MessageBox.Show(((num6 > 0) ? text4.Substring(0, Math.Min(num6, 6000)) : text4.Substring(0, Math.Min(text4.Length, 6000))) + "\n(full text in TABMP_hunt.txt)", "TABMP - hunt", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		return result;
		void Note(string m)
		{
			log.AppendLine(m);
			try
			{
				File.WriteAllText(LogDir.File(modDir, "TABMP_hunt.txt"), log.ToString());
			}
			catch
			{
			}
		}
		(long diverged, string result) Run(string instance, string extra)
		{
			DateTime started = DateTime.Now;
			string arguments = "--replay \"" + rec.FullName + "\" --unattended --auto --instance " + instance + " " + extra;
			Note("  running " + instance + ": " + extra);
			try
			{
				using Process process = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, arguments)
				{
					UseShellExecute = false
				});
				process.WaitForExit();
			}
			catch (Exception ex)
			{
				Note("    failed to start: " + ex.Message);
				return (diverged: -2L, result: "failed");
			}
			DirectoryInfo directoryInfo3 = (from d in rec.GetDirectories("replay-*")
				where d.Name.EndsWith("-" + instance) && d.CreationTime >= started.AddSeconds(-5.0)
				orderby d.Name descending
				select d).FirstOrDefault();
			string text5 = ((directoryInfo3 == null) ? null : Path.Combine(directoryInfo3.FullName, "report.txt"));
			if (text5 == null || !File.Exists(text5))
			{
				Note("    no report (the game closed early?)");
				return (diverged: -2L, result: "no report");
			}
			string text6 = File.ReadLines(text5).FirstOrDefault() ?? "";
			Note($"    {(DateTime.Now - started).TotalMinutes:0.0} min: {text6}");
			Match match = Regex.Match(text6, "DIVERGED at tick (\\d+)");
			return (diverged: match.Success ? long.Parse(match.Groups[1].Value) : (-1), result: text6);
		}
	}

	/// <summary>--compare-all: compares every replay of a recording (made by this version) with the recording and with the first replay.</summary>
	private static int CompareAll(string modDir, string recArg, bool quiet = false)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(modDir, "runs"));
		DirectoryInfo directoryInfo2 = ((recArg == "latest") ? (from d in directoryInfo.GetDirectories("rec-*")
			orderby d.Name descending
			select d).FirstOrDefault() : new DirectoryInfo(Directory.Exists(recArg) ? recArg : Path.Combine(directoryInfo.FullName, recArg)));
		StringBuilder stringBuilder = new StringBuilder();
		if (directoryInfo2 == null || !directoryInfo2.Exists)
		{
			stringBuilder.AppendLine("Recording not found: " + recArg);
		}
		else
		{
			List<DirectoryInfo> list = (from d in directoryInfo2.GetDirectories("replay-*")
				orderby d.Name
				select d).ToList();
			string value2;
			List<DirectoryInfo> list2 = list.Where((DirectoryInfo d) => RunFiles.ReadHeader(d.FullName).TryGetValue("version", out value2) && value2 == (TABMP.ModInfo.Version)).ToList();
			stringBuilder.AppendLine(string.Format("Recording {0}: {1} replays by TABMP {2}", directoryInfo2.Name, list2.Count, (TABMP.ModInfo.Version)) + ((list.Count > list2.Count) ? $" ({list.Count - list2.Count} by older versions skipped)" : ""));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Each replay against the recording:");
			StringBuilder stringBuilder2 = new StringBuilder();
			foreach (DirectoryInfo item in list2)
			{
				long firstDiff;
				long common;
				string value = RunFiles.Compare(directoryInfo2.FullName, item.FullName, out firstDiff, out common);
				stringBuilder.AppendLine(string.Format("  {0,-60} {1}", item.Name, (firstDiff < 0) ? ("MATCH over " + common + " ticks") : ("diverged at tick " + firstDiff)));
				stringBuilder2.AppendLine("==== " + directoryInfo2.Name + " vs " + item.Name).AppendLine(value);
			}
			if (list2.Count > 1)
			{
				stringBuilder.AppendLine();
				stringBuilder.AppendLine("Each replay against the first replay (" + list2[0].Name + "):");
				foreach (DirectoryInfo item2 in list2.Skip(1))
				{
					long firstDiff2;
					long common2;
					string text = RunFiles.Compare(list2[0].FullName, item2.FullName, out firstDiff2, out common2);
					string arg = text.Split('\n').FirstOrDefault((string l) => l.StartsWith("Trace hashes"))?.Trim() ?? "";
					stringBuilder.AppendLine(string.Format("  {0,-60} {1}  {2}", item2.Name, (firstDiff2 < 0) ? ("MATCH over " + common2 + " ticks") : ("diverged at tick " + firstDiff2), arg));
					stringBuilder2.AppendLine("==== " + list2[0].Name + " vs " + item2.Name).AppendLine(text);
				}
			}
			if (DrawReader.Exists(directoryInfo2.FullName))
			{
				foreach (DirectoryInfo item3 in list2.Where((DirectoryInfo d) => DrawReader.Exists(d.FullName)))
				{
					RunFiles.Compare(directoryInfo2.FullName, item3.FullName, out var firstDiff3, out var _);
					stringBuilder.AppendLine();
					stringBuilder.AppendLine("Random draws, recording vs " + item3.Name + ((firstDiff3 >= 0) ? $" (state diverged at tick {firstDiff3}):" : ":"));
					try
					{
						stringBuilder.Append(DrawCompare.Compare(directoryInfo2.FullName, item3.FullName, "rec", "replay", firstDiff3, (firstDiff3 >= 0) ? MovedIds(directoryInfo2.FullName, item3.FullName, firstDiff3) : null));
					}
					catch (Exception ex)
					{
						stringBuilder.AppendLine("  draw comparison failed: " + ex.Message);
					}
				}
			}
			List<DirectoryInfo> list3 = list2.Where((DirectoryInfo d) => File.Exists(Path.Combine(d.FullName, "fields.bin"))).ToList();
			if (File.Exists(Path.Combine(directoryInfo2.FullName, "fields.bin")) && list3.Count >= 1)
			{
				DirectoryInfo directoryInfo3 = list3[list3.Count - 1];
				stringBuilder.AppendLine();
				stringBuilder.AppendLine("Field-level comparison of the recording with the latest --fields replay (" + directoryInfo3.Name + "):");
				stringBuilder.Append(DetailCompare.Compare(directoryInfo2.FullName, directoryInfo3.FullName, "recording", "replay"));
			}
			if (list3.Count >= 2)
			{
				DirectoryInfo directoryInfo4 = list3[list3.Count - 2];
				DirectoryInfo directoryInfo5 = list3[list3.Count - 1];
				stringBuilder.AppendLine();
				stringBuilder.AppendLine("Field-level comparison of the two latest --fields replays (" + directoryInfo4.Name + " vs " + directoryInfo5.Name + "):");
				stringBuilder.Append(DetailCompare.Compare(directoryInfo4.FullName, directoryInfo5.FullName, "A", "B"));
			}
			stringBuilder.AppendLine().AppendLine("Details:").Append(stringBuilder2);
		}
		string text2 = stringBuilder.ToString();
		try
		{
			File.WriteAllText(LogDir.File(modDir, "TABMP_compare.txt"), text2);
		}
		catch
		{
		}
		int num = text2.IndexOf("Details:");
		if (!quiet)
		{
			MessageBox.Show(((num > 0) ? text2.Substring(0, num) : text2) + "\n(full details in TABMP_compare.txt)", "TABMP - compare all", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		}
		return 0;
	}

	/// <summary>--compare-coop: compares the latest co-op host recording with the client's run of the same game (and shows both coop.txt files).</summary>
	private static int CompareCoop(string modDir)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(modDir, "runs"));
		StringBuilder stringBuilder = new StringBuilder();
		string value;
		DirectoryInfo directoryInfo2 = (directoryInfo.Exists ? (from d in directoryInfo.GetDirectories("rec-*")
			where RunFiles.ReadHeader(d.FullName).TryGetValue("mode", out value) && value.StartsWith("host")
			orderby d.Name descending
			select d).FirstOrDefault() : null);
		DirectoryInfo directoryInfo3 = null;
		if (directoryInfo2 != null)
		{
			DirectoryInfo directoryInfo4 = new DirectoryInfo(Path.Combine(directoryInfo.FullName, "coop-" + directoryInfo2.Name));
			if (directoryInfo4.Exists)
			{
				directoryInfo3 = (from d in directoryInfo4.GetDirectories("replay-*")
					orderby d.Name descending
					select d).FirstOrDefault();
			}
		}
		if (directoryInfo2 == null)
		{
			stringBuilder.AppendLine("No co-op host recording found (runs\\rec-* recorded with --host).");
		}
		else if (directoryInfo3 == null)
		{
			stringBuilder.AppendLine("Host recording " + directoryInfo2.Name + ": the client's run (runs\\coop-" + directoryInfo2.Name + "\\replay-*) wasn't found - was the client on another PC? Copy its coop-" + directoryInfo2.Name + " folder into runs.");
		}
		else
		{
			stringBuilder.AppendLine("Co-op session " + directoryInfo2.Name + ": host recording vs the client's run " + directoryInfo3.Name);
			stringBuilder.AppendLine();
			DirectoryInfo[] array = new DirectoryInfo[2] { directoryInfo2, directoryInfo3 };
			foreach (DirectoryInfo directoryInfo5 in array)
			{
				string path = Path.Combine(directoryInfo5.FullName, "coop.txt");
				stringBuilder.AppendLine(((directoryInfo5 == directoryInfo2) ? "HOST" : "CLIENT") + " coop.txt:");
				stringBuilder.AppendLine(File.Exists(path) ? ("  " + string.Join("\n  ", File.ReadAllLines(path))) : "  (none)");
			}
			stringBuilder.AppendLine();
			stringBuilder.Append(RunFiles.Compare(directoryInfo2.FullName, directoryInfo3.FullName, out var firstDiff, out var _));
			if (DrawReader.Exists(directoryInfo2.FullName) && DrawReader.Exists(directoryInfo3.FullName))
			{
				stringBuilder.AppendLine();
				stringBuilder.AppendLine("Random draws, host vs client:");
				stringBuilder.Append(DrawCompare.Compare(directoryInfo2.FullName, directoryInfo3.FullName, "host", "client", firstDiff, (firstDiff >= 0) ? MovedIds(directoryInfo2.FullName, directoryInfo3.FullName, firstDiff) : null));
			}
		}
		string text = stringBuilder.ToString();
		try
		{
			File.WriteAllText(LogDir.File(modDir, "TABMP_coop_compare.txt"), text);
		}
		catch
		{
		}
		MessageBox.Show((text.Length > 5000) ? (text.Substring(0, 5000) + "\n... (full text in TABMP_coop_compare.txt)") : text, "TABMP - co-op comparison", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		return 0;
	}

	/// <summary>Up to 4 entity ids whose position or type differs between two runs at the first snapshot at or after tick <paramref name="fd"/>.</summary>
	private static List<ulong> MovedIds(string a, string b, long fd)
	{
		List<ulong> list = new List<ulong>();
		try
		{
			Dictionary<long, byte[]> dictionary = RunFiles.ReadSnaps(a);
			Dictionary<long, byte[]> sb = RunFiles.ReadSnaps(b);
			foreach (long item in (from k in dictionary.Keys
				where k >= fd && sb.ContainsKey(k)
				orderby k
				select k).Take(1))
			{
				Dictionary<ulong, RunFiles.SnapRow> dictionary2 = RunFiles.ParseSnap(RunFiles.Inflate(dictionary[item])).Rows.ToDictionary((RunFiles.SnapRow r) => r.Id);
				Dictionary<ulong, RunFiles.SnapRow> dictionary3 = RunFiles.ParseSnap(RunFiles.Inflate(sb[item])).Rows.ToDictionary((RunFiles.SnapRow r) => r.Id);
				foreach (ulong item2 in from x in dictionary2.Keys.Union(dictionary3.Keys)
					orderby x
					select x)
				{
					RunFiles.SnapRow value;
					bool num = dictionary2.TryGetValue(item2, out value);
					RunFiles.SnapRow value2;
					bool flag = dictionary3.TryGetValue(item2, out value2);
					if (!num || !flag || value.X != value2.X || value.Y != value2.Y || value.Type != value2.Type)
					{
						list.Add(item2);
						if (list.Count >= 4)
						{
							break;
						}
					}
				}
			}
		}
		catch
		{
		}
		return list;
	}

	/// <summary>--compare: compares two runs tick by tick (a replay with its recording when only one is given) and writes the result.</summary>
	private static int Compare(string modDir, string a, string b)
	{
		string text = R(a);
		string text2 = R(b);
		string text3;
		if (text == null || text2 == null)
		{
			text3 = "Run folder not found: " + ((text == null) ? a : b);
		}
		else
		{
			text3 = RunFiles.Compare(text, text2, out var _, out var _);
			try
			{
				File.WriteAllText(Path.Combine(text2, "compare-with-" + Path.GetFileName(text) + ".txt"), text3);
			}
			catch
			{
			}
		}
		try
		{
			File.WriteAllText(LogDir.File(modDir, "TABMP_compare.txt"), text3);
		}
		catch
		{
		}
		MessageBox.Show((text3.Length > 3000) ? (text3.Substring(0, 3000) + "\n... (full text in TABMP_compare.txt)") : text3, "TABMP - compare", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		return 0;
		string R(string x)
		{
			string text4 = Path.Combine(modDir, "runs");
			if (x.StartsWith("latest", StringComparison.OrdinalIgnoreCase))
			{
				DirectoryInfo directoryInfo = (from d in new DirectoryInfo(text4).GetDirectories("rec-*")
					orderby d.Name descending
					select d).FirstOrDefault();
				if (directoryInfo == null)
				{
					return null;
				}
				if (!x.Contains(":"))
				{
					return directoryInfo.FullName;
				}
				int num = int.Parse(x.Substring(x.IndexOf(':') + 1));
				return (from d in directoryInfo.GetDirectories("replay-*")
					orderby d.Name descending
					select d).Skip(num - 1).FirstOrDefault()?.FullName;
			}
			string[] array = new string[3]
			{
				x,
				Path.Combine(text4, x),
				Path.Combine(modDir, x)
			};
			foreach (string path in array)
			{
				if (Directory.Exists(path))
				{
					return Path.GetFullPath(path);
				}
			}
			return null;
		}
	}

	/// <summary>The first folder from <paramref name="start"/> upwards that contains TheyAreBillions.exe (unused: <see cref="GameFolder"/> does this now).</summary>
	private static string FindGameDir(string start)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(start);
		int num = 0;
		while (num < 5 && directoryInfo != null)
		{
			if (File.Exists(Path.Combine(directoryInfo.FullName, "TheyAreBillions.exe")))
			{
				return directoryInfo.FullName;
			}
			num++;
			directoryInfo = directoryInfo.Parent;
		}
		return null;
	}

	/// <summary>
	/// --from-menu &lt;action&gt;: the in-game Multiplayer menu restarted the game. Puts the choice (host-new with the map
	/// options, host-load with a save, join with an address or invite, or menu) into the launcher settings and starts
	/// the game with them. Returns -1 if the options are incomplete, so the launcher window opens instead.
	/// </summary>
	private static int FromMenu(string gameDir, string modDir, string iniPath, Config cfg, string action, Dictionary<string, string> o)
	{
		string path = Path.Combine(modDir, "TABMP_launcher.ini");
		LauncherSettings launcherSettings = LauncherSettings.Load(path);
		if (string.IsNullOrWhiteSpace(launcherSettings.Name) || gameDir == null || !GameFolder.IsSupported(gameDir))
		{
			return -1;
		}
		switch (action)
		{
		case "host-new":
		{
			launcherSettings.Hosting = true;
			launcherSettings.HostGame = "new";
			launcherSettings.SeedRandom = true;
			if (int.TryParse(Opt("--theme"), out var result2))
			{
				launcherSettings.NewTheme = result2;
			}
			int num2 = Nearest(SeedBook.Durations, Opt("--duration"));
			if (num2 >= 0)
			{
				launcherSettings.NewDur = num2;
			}
			int num3 = Nearest(SeedBook.Populations, Opt("--population"));
			if (num3 >= 0)
			{
				launcherSettings.NewPop = num3;
			}
			if (Opt("--menu-name") != "")
			{
				launcherSettings.NewName = Opt("--menu-name");
			}
			break;
		}
		case "host-load":
			if (Opt("--save") == "")
			{
				return -1;
			}
			launcherSettings.Hosting = true;
			launcherSettings.HostGame = "load";
			launcherSettings.HostSave = Opt("--save");
			break;
		case "join":
		{
			string text = Opt("--target").Trim();
			Invite invite = Invite.Find(text);
			if (invite != null)
			{
				launcherSettings.JoinPort = invite.Port;
				launcherSettings.JoinPassword = invite.Password;
				string joinAddress = invite.Addresses[0];
				if (invite.Addresses.Count > 1)
				{
					foreach (string item in invite.Addresses.OrderBy((string x) => (!x.StartsWith("192.168.") && !x.StartsWith("10.") && !x.StartsWith("172.")) ? 1 : 0))
					{
						if (StatusServer.Query(item, invite.Port, 1500, out var _) != null)
						{
							joinAddress = item;
							break;
						}
					}
				}
				launcherSettings.JoinAddress = joinAddress;
			}
			else
			{
				if (text.StartsWith("tabmp://", StringComparison.OrdinalIgnoreCase) || text == "")
				{
					return -1;
				}
				int num = text.LastIndexOf(':');
				if (num > 0 && text.IndexOf(':') == num && int.TryParse(text.Substring(num + 1), out var result) && result > 0 && result < 65536)
				{
					launcherSettings.JoinPort = result;
					text = text.Substring(0, num);
				}
				launcherSettings.JoinAddress = text;
			}
			launcherSettings.Hosting = false;
			launcherSettings.AddRecent(launcherSettings.JoinAddress);
			break;
		}
		case "menu":
			MainForm.ApplyMenu(cfg, launcherSettings);
			cfg.ModDir = modDir;
			return RunGame(gameDir, modDir, cfg);
		default:
			return -1;
		}
		try
		{
			launcherSettings.Save(path);
		}
		catch
		{
		}
		MainForm.ApplyPlay(cfg, launcherSettings);
		cfg.ModDir = modDir;
		try
		{
			cfg.Save(iniPath);
		}
		catch
		{
		}
		return RunGame(gameDir, modDir, cfg);
		static int Nearest(float[] list, string v)
		{
			if (!float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var result3))
			{
				return -1;
			}
			int num4 = 0;
			for (int i = 1; i < list.Length; i++)
			{
				if (Math.Abs(list[i] - result3) < Math.Abs(list[num4] - result3))
				{
					num4 = i;
				}
			}
			return num4;
		}
		string Opt(string k)
		{
			if (!o.TryGetValue(k, out var value))
			{
				return "";
			}
			return value;
		}
	}

	/// <summary>
	/// Starts the game with the mod: a new AppDomain based in the game folder (so the game finds its files and its
	/// .config) runs <see cref="Boot.Run"/>, which loads the game and the mod's patches. A start failure is written to
	/// TABMP_crash.txt and shown.
	/// </summary>
	private static int RunGame(string gameDir, string modDir, Config cfg)
	{
		// 0.19.7: every step logged (logs\TABMP_launcher.log); a failure before the game's own log opens (creating the
		// game's AppDomain, loading the mod into it) used to end the launcher without a trace.
		string step = "preparing the start";
		try
		{
			LauncherLog.Info($"Starting the game: mode {cfg.Mode}, engine {cfg.Engine}{(string.IsNullOrEmpty(cfg.Instance) ? "" : (", instance " + cfg.Instance))}");
			step = "creating the game's AppDomain (base " + gameDir + ")";
			LauncherLog.Info("Step: " + step);
			AppDomainSetup info = new AppDomainSetup
			{
				ApplicationBase = gameDir,
				ConfigurationFile = Path.Combine(gameDir, "TheyAreBillions.exe.config"),
				ApplicationName = "TheyAreBillions"
			};
			AppDomain appDomain = AppDomain.CreateDomain("TheyAreBillions", null, info);
			step = "loading the mod into it (" + typeof(Boot).Assembly.Location + ")";
			LauncherLog.Info("Step: " + step);
			Boot boot = (Boot)appDomain.CreateInstanceFromAndUnwrap(typeof(Boot).Assembly.Location, typeof(Boot).FullName);
			step = "running the game (Boot.Run; from here on the game writes its own log in the logs folder)";
			LauncherLog.Info("Step: " + step);
			int num = boot.Run(gameDir, modDir, cfg.Serialize());
			LauncherLog.Info("The game ended with exit code " + num);
			return num;
		}
		catch (Exception ex) when (!(ex is ThreadAbortException))
		{
			LauncherLog.Error("Starting the game failed while " + step, ex);
			try
			{
				File.WriteAllText(LogDir.File(modDir, "TABMP_crash.txt"), DateTime.Now.ToString() + "\r\nWhile " + step + "\r\n" + ex);
			}
			catch
			{
			}
			MessageBox.Show("TABMP failed to start the game while " + step + ":\n\n" + ex.GetType().Name + ": " + ex.Message + "\n\nDetails are in " + (LauncherLog.FilePath ?? "TABMP_crash.txt") + " - please attach it to a bug report.", "TABMP", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			return 1;
		}
	}
}
