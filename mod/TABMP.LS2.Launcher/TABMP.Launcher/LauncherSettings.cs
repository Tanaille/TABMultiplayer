using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TABMP.Launcher;

/// <summary>
/// The launcher's remembered choices, kept in TABMP_launcher.ini in the mod folder (key=value lines, ; comments).
/// Unknown keys are ignored and missing ones keep their defaults, so files from other versions load.
/// </summary>
internal sealed class LauncherSettings
{
	/// <summary>The player name shown to the other players.</summary>
	public string Name = Environment.UserName;

	/// <summary>The last choice on the Play page: host (true) or join.</summary>
	public bool Hosting = true;

	/// <summary>Players in a hosted game (2-8; 3+ is a party game).</summary>
	public int Players = 2;

	/// <summary>The port to host on, and the port to join when the address doesn't give one.</summary>
	public int Port = 27077;

	public int JoinPort = 27077;

	/// <summary>Input delay in ticks: 0 = automatic, else 3, 6 or 9 (100, 200, 300 ms).</summary>
	public int Delay;

	/// <summary>The monitor to open the game on (0 = the game's choice).</summary>
	public int Monitor;

	/// <summary>The last address or invite link joined, and up to 8 recent hosts (; separated).</summary>
	public string JoinAddress = "";

	public string Recent = "";

	/// <summary>Window size ("1280x720", "1600x900", "1920x1080"; "" = the game's setting).</summary>
	public string Window = "";

	/// <summary>Quick start: the colony starts with 999 of every resource (for testing).</summary>
	public bool QuickStart;

	/// <summary>mc19: quick start without researching every technology (to test research).</summary>
	public bool QuickNoResearch;

	/// <summary>Repair or resync automatically after a desync.</summary>
	public bool AutoResync = true;

	/// <summary>Co-op display: the other players' order and building markers, map pings (with sound and duration), the info panel and building ghosts.</summary>
	public bool ShowMoveMarkers = true;

	public bool ShowBuildMarkers = true;

	public bool ShowPings = true;

	public bool PingSound = true;

	/// <summary>0.20.2: invite links carry only the internet address (this PC's LAN address left out).</summary>
	public bool InviteNoLan;

	public bool ShowInfo = true;

	public bool ShowGhosts = true;

	public int PingSeconds = 5;

	/// <summary>Full diagnostic logging in co-op games (slower; for reproducing a bug).</summary>
	public bool CoopDiagnostics;

	/// <summary>The test keys: Ctrl+Shift+F11 / F12 end the game, D / G / O force a desync.</summary>
	public bool EndTestKeys;

	/// <summary>Delete old run folders automatically, keeping the newest <see cref="KeepRuns"/>.</summary>
	public bool AutoClean = true;

	public int KeepRuns = 3;

	/// <summary>Bug reports: anonymize the logs (user and PC names, user folder path, public IP addresses).</summary>
	public bool BugPrivacy = true;

	/// <summary>The engine to run: "woven" (the game's DXVision with the hooks woven in) is the only one offered.</summary>
	public string Engine = "woven";

	/// <summary>What the host starts: "new" survival map, "load" a save, or "" (the player starts one in the game).</summary>
	public string HostGame = "";

	/// <summary>A new map's name, seed (if not random), theme, and duration and population as indexes into <see cref="SeedBook"/>'s steps.</summary>
	public string NewName = "TABMP co-op";

	public string NewSeed = "";

	/// <summary>The save to host.</summary>
	public string HostSave = "";

	public int NewTheme = 1;

	public int NewDur = 2;

	public int NewPop = 3;

	/// <summary>0.16.0: the new map's area scale, x1-x2 in quarters.</summary>
	public double MapScale = 1.0;

	/// <summary>0.19.1: zombies on larger maps (see Config.ZombieSpread / ZombieTypes / ZombieExtras).</summary>
	public int ZombieSpread;

	public int ZombieTypes;

	public int ZombieExtras;

	/// <summary>Multi-colony: colonies on a new map (1 = the game's own), and their options (see Config.Colonies,
	/// EvenStarts, BandDensity, ColonyExtras).</summary>
	public int Colonies = 1;

	/// <summary>mc39: the Multi-colony tick box (off: the game's own single colony; on: 2 colonies for now).</summary>
	public bool MultiColony;

	public bool EvenStarts = true;

	public double BandDensity = 1.0;

	public bool ColonyExtras = true;

	public bool SeedRandom = true;

	/// <summary>The game password set when hosting, and the one used to join.</summary>
	public string HostPassword = "";

	public string JoinPassword = "";

	/// <summary>Open the host's port on the router with UPnP.</summary>
	public bool Upnp = true;

	/// <summary>Check GitHub for a newer release at start.</summary>
	public bool CheckUpdates = true;

	/// <summary>Not used any more: a host always runs the multi-core simulation (kept so the file keeps its key).</summary>
	public bool MultiCore;

	/// <summary>Worker threads for the multi-core simulation (0 = automatic).</summary>
	public int Threads;

	/// <summary>Not used any more: smooth frames between ticks are always on.</summary>
	public bool Smooth = true;

	/// <summary>The recent hosts, newest first.</summary>
	public IEnumerable<string> RecentHosts => Recent.Split(new char[1] { ';' }, StringSplitOptions.RemoveEmptyEntries);

	/// <summary>Puts a host first in the recent list (no duplicates, at most 8).</summary>
	public void AddRecent(string host)
	{
		if (!string.IsNullOrWhiteSpace(host))
		{
			IEnumerable<string> values = new string[1] { host.Trim() }.Concat(RecentHosts.Where((string h) => !string.Equals(h, host.Trim(), StringComparison.OrdinalIgnoreCase))).Take(8);
			Recent = string.Join(";", values);
		}
	}

	/// <summary>Reads the settings file (defaults if it doesn't exist); numbers are clamped where a range applies.</summary>
	public static LauncherSettings Load(string path)
	{
		LauncherSettings launcherSettings = new LauncherSettings();
		if (!File.Exists(path))
		{
			return launcherSettings;
		}
		string[] array = File.ReadAllLines(path);
		foreach (string text in array)
		{
			int num = text.IndexOf('=');
			string v;
			if (num > 0 && !text.TrimStart().StartsWith(";"))
			{
				string text2 = text.Substring(0, num).Trim().ToLowerInvariant();
				v = text.Substring(num + 1).Trim();
				switch (text2)
				{
				case "name":
					launcherSettings.Name = v;
					break;
				case "hosting":
					launcherSettings.Hosting = B();
					break;
				case "players":
					launcherSettings.Players = Math.Max(2, Math.Min(8, I(2)));
					break;
				case "port":
					launcherSettings.Port = I(27077);
					break;
				case "joinport":
					launcherSettings.JoinPort = I(27077);
					break;
				case "inputdelay":
					launcherSettings.Delay = I(0);
					break;
				case "monitor":
					launcherSettings.Monitor = I(0);
					break;
				case "join":
					launcherSettings.JoinAddress = v;
					break;
				case "recent":
					launcherSettings.Recent = v;
					break;
				case "window":
					launcherSettings.Window = v;
					break;
				case "quickstart":
					launcherSettings.QuickStart = B();
					break;
				case "quicknoresearch":
					launcherSettings.QuickNoResearch = B();
					break;
				case "multicore":
					launcherSettings.MultiCore = B();
					break;
				case "smooth":
					launcherSettings.Smooth = B();
					break;
				case "threads":
					launcherSettings.Threads = I(0);
					break;
				case "autoresync":
					launcherSettings.AutoResync = B();
					break;
				case "showmovemarkers":
					launcherSettings.ShowMoveMarkers = B();
					break;
				case "showbuildmarkers":
					launcherSettings.ShowBuildMarkers = B();
					break;
				case "showghosts":
					launcherSettings.ShowGhosts = B();
					break;
				case "showpings":
					launcherSettings.ShowPings = B();
					break;
				case "showinfo":
					launcherSettings.ShowInfo = B();
					break;
				case "pingsound":
					launcherSettings.PingSound = B();
					break;
				case "invitenolan":
					launcherSettings.InviteNoLan = B();
					break;
				case "pingseconds":
					launcherSettings.PingSeconds = Math.Max(1, Math.Min(30, I(5)));
					break;
				case "coopdiagnostics":
					launcherSettings.CoopDiagnostics = B();
					break;
				case "endtestkeys":
					launcherSettings.EndTestKeys = B();
					break;
				case "cleanruns":
					launcherSettings.AutoClean = B();
					break;
				case "keeprecordings":
					launcherSettings.KeepRuns = Math.Max(1, I(3));
					break;
				case "reportprivacy":
					launcherSettings.BugPrivacy = B();
					break;
				case "hostgame":
					launcherSettings.HostGame = ((v == "new" || v == "load") ? v : "");
					break;
				case "newname":
					launcherSettings.NewName = v;
					break;
				case "newseed":
					launcherSettings.NewSeed = v;
					break;
				case "seedrandom":
					launcherSettings.SeedRandom = B();
					break;
				case "hostsave":
					launcherSettings.HostSave = v;
					break;
				case "newtheme":
					launcherSettings.NewTheme = I(1);
					break;
				case "newdur":
					launcherSettings.NewDur = Math.Max(0, Math.Min(3, I(2)));
					break;
				case "newpop":
					launcherSettings.NewPop = Math.Max(0, Math.Min(5, I(3)));
					break;
				case "mapscale":
				{
					double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms);
					launcherSettings.MapScale = Math.Max(SeedBook.MinMapScale, Math.Min(SeedBook.MaxMapScale, Math.Round(ms * 4.0) / 4.0));
					break;
				}
				case "zombiespread":
					launcherSettings.ZombieSpread = Math.Max(0, Math.Min(2, I(0)));
					break;
				case "zombietypes":
					launcherSettings.ZombieTypes = Math.Max(0, Math.Min(1, I(0)));
					break;
				case "zombieextras":
					launcherSettings.ZombieExtras = Math.Max(0, Math.Min(1, I(0)));
					break;
				case "colonies":
					launcherSettings.Colonies = Math.Max(1, Math.Min(2, I(1)));
					break;
				case "multicolony":
					launcherSettings.MultiColony = B();
					break;
				case "evenstarts":
					launcherSettings.EvenStarts = B();
					break;
				case "banddensity":
				{
					double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bd);
					launcherSettings.BandDensity = Math.Max(0.0, Math.Min(4.0, bd));
					break;
				}
				case "colonyextras":
					launcherSettings.ColonyExtras = B();
					break;
				case "hostpassword":
					launcherSettings.HostPassword = v;
					break;
				case "joinpassword":
					launcherSettings.JoinPassword = v;
					break;
				case "upnp":
					launcherSettings.Upnp = B();
					break;
				case "checkupdates":
					launcherSettings.CheckUpdates = B();
					break;
				}
			}
			bool B()
			{
				if (!(v == "1"))
				{
					return v.ToLowerInvariant() == "true";
				}
				return true;
			}
			int I(int d)
			{
				if (!int.TryParse(v, out var result))
				{
					return d;
				}
				return result;
			}
		}
		return launcherSettings;
	}

	/// <summary>Writes every setting to the file.</summary>
	public void Save(string path)
	{
		File.WriteAllLines(path, new string[]
		{
			"; TABMP launcher settings",
			"name=" + Name,
			"hosting=" + b(Hosting),
			"players=" + Players,
			"port=" + Port,
			"joinport=" + JoinPort,
			"inputdelay=" + Delay,
			"monitor=" + Monitor,
			"join=" + JoinAddress,
			"recent=" + Recent,
			"window=" + Window,
			"quickstart=" + b(QuickStart),
			"quicknoresearch=" + b(QuickNoResearch),
			"multicore=" + b(MultiCore),
			"threads=" + Threads,
			"smooth=" + b(Smooth),
			"autoresync=" + b(AutoResync),
			"showmovemarkers=" + b(ShowMoveMarkers),
			"showbuildmarkers=" + b(ShowBuildMarkers),
			"showghosts=" + b(ShowGhosts),
			"showpings=" + b(ShowPings),
			"showinfo=" + b(ShowInfo),
			"pingsound=" + b(PingSound),
			"invitenolan=" + b(InviteNoLan),
			"pingseconds=" + PingSeconds,
			"coopdiagnostics=" + b(CoopDiagnostics),
			"endtestkeys=" + b(EndTestKeys),
			"cleanruns=" + b(AutoClean),
			"keeprecordings=" + KeepRuns,
			"reportprivacy=" + b(BugPrivacy),
			"engine=" + Engine,
			"hostgame=" + HostGame,
			"newname=" + NewName,
			"newseed=" + NewSeed,
			"seedrandom=" + b(SeedRandom),
			"hostsave=" + HostSave,
			"newtheme=" + NewTheme,
			"newdur=" + NewDur,
			"newpop=" + NewPop,
			"mapscale=" + MapScale.ToString(System.Globalization.CultureInfo.InvariantCulture),
			"zombiespread=" + ZombieSpread,
			"zombietypes=" + ZombieTypes,
			"zombieextras=" + ZombieExtras,
			"colonies=" + Colonies,
			"multicolony=" + b(MultiColony),
			"evenstarts=" + b(EvenStarts),
			"banddensity=" + BandDensity.ToString(System.Globalization.CultureInfo.InvariantCulture),
			"colonyextras=" + b(ColonyExtras),
			"hostpassword=" + HostPassword,
			"joinpassword=" + JoinPassword,
			"upnp=" + b(Upnp),
			"checkupdates=" + b(CheckUpdates)
		});
		static string b(bool x)
		{
			if (!x)
			{
				return "0";
			}
			return "1";
		}
	}
}
