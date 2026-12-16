using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using TABMP.Net;

namespace TABMP.Launcher;

/// <summary>
/// The launcher window. Pages: Play (host or join: name, port, password, input delay, firewall and addresses, the
/// host's lobby), Game setup (what the host starts, and the list of maps played), Options (co-op display), Diagnostics
/// (record / replay tools, logs, bug report) and About / install (game folder, updates).
/// <para>Closing with Launch sets <see cref="Result"/> to the config to start the game with; <see cref="Program"/>
/// then starts it. Settings are kept in <see cref="LauncherSettings"/> and saved when the window closes.</para>
/// <para>The layout is written in 96-dpi units; the form scales itself (AutoScaleMode.Dpi). Controls added later at
/// run time (list rows, prompts) are scaled by hand with <see cref="S"/>.</para>
/// </summary>
internal sealed class MainForm : Form
{
	// ---- Game setup page: what the host starts (new map / save / by hand), the saves, and the map list.
	private Label _hostGameSummary;

	private Button _gNew;

	private Button _gLoad;

	private Button _gHand;

	private Panel _gpNew;

	private Panel _gpLoad;

	private Panel _gpHand;

	private Panel _gSaves;

	private Panel _gSeeds;

	private TextBox _gName;

	private TextBox _gSeed;

	private ComboBox _gTheme;

	private ComboBox _gDur;

	private ComboBox _gPop;

	private DarkCheck _gRandom;

	private TrackBar _gSize;

	private Label _gSizeText;

	private Label _gThemeNote;

	private ComboBox _gZSpread;

	private ComboBox _gZTypes;

	private ComboBox _gZExtras;

	// multi-colony (mc38): colonies on a new map and their options
	private ComboBox _gColonies;

	private Panel _gcSize;

	private Panel _gcColony;

	private DarkCheck _gMulti;

	private ComboBox _gBand;

	private DarkCheck _gEven;

	private DarkCheck _gColExtras;

	private static readonly double[] BandValues = new double[6] { 0.0, 0.5, 1.0, 1.5, 2.0, 3.0 };

	private Label _gSavesNote;

	/// <summary>What the game reported last time it ran (save folder, map themes and which are locked), see <see cref="LoadGameInfo"/>.</summary>
	private GameInfo _info = new GameInfo();

	/// <summary>The theme type of each entry in the theme list.</summary>
	private List<int> _themeTypes = new List<int>();

	/// <summary>The maps played (<see cref="SeedBook"/>) and the one selected.</summary>
	private List<SeedEntry> _seeds = new List<SeedEntry>();

	private SeedEntry _seedSel;

	/// <summary>True while the game setup page is being filled (its change handlers do nothing).</summary>
	private bool _gLoading;

	/// <summary>Short names for theme types, for a map in the list when the game's names aren't known.</summary>
	private static readonly string[] FallbackThemes = new string[7] { "", "BR", "TM", "AL", "DS", "FA", "VO" };

	/// <summary>The game's map themes (type, name, menu order), used until the game has run once and reported its own.</summary>
	private static readonly (int type, string name, int order)[] KnownThemes = new(int, string, int)[6]
	{
		(5, "The Deep Forest", 1),
		(1, "The Dark Moorland", 2),
		(2, "The Peaceful Lowlands", 3),
		(3, "The Frozen Highlands", 4),
		(4, "The Desolated Wasteland", 5),
		(6, "Caustic Lands", 6)
	};

	/// <summary>The themes came from the game (so locked maps are known).</summary>
	private bool _themesFromGame;

	/// <summary>An invite from the command line, applied to the Join page when the window opens.</summary>
	public static Invite PendingInvite;

	/// <summary>True while an invite is being filled in (the address box's change handler does nothing).</summary>
	private bool _applyingInvite;

	// ---- Updates
	private Label _updLabel;

	private Label _updStatus;

	private Button _updInstall;

	/// <summary>The newer release found, if any.</summary>
	private Updater.Release _update;

	/// <summary>The UPnP test's log has been opened.</summary>
	private bool _upnpLog;

	/// <summary>The config to start the game with, set by Launch (null if the window was closed).</summary>
	public Config Result;

	/// <summary>The config read at start; the launcher's choices are applied to it.</summary>
	private readonly Config _cfg;

	private readonly LauncherSettings _s;

	private readonly string _modDir;

	private readonly string _settingsPath;

	/// <summary>This exe (to start the test tools and to register the tabmp:// link type).</summary>
	private readonly string _exe;

	private string _gameDir;

	/// <summary>The page area, the pages by key (play, game, options, diag, about) and their navigation buttons.</summary>
	private readonly Panel _content = new Panel();

	private readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();

	private readonly Dictionary<string, Button> _nav = new Dictionary<string, Button>();

	/// <summary>Every 3 s: refreshes the host's lobby while the Join page is shown.</summary>
	private readonly Timer _timer = new Timer
	{
		Interval = 3000
	};

	// ---- Play page
	private TextBox _name;

	private Button _bHost;

	private Button _bJoin;

	private Button _launch;

	private Panel _hostPanel;

	private Panel _joinPanel;

	private ComboBox _players;

	private ComboBox _delay;

	private ComboBox _window;

	private ComboBox _joinAddr;

	private NumericUpDown _port;

	private NumericUpDown _joinPort;

	private NumericUpDown _monitor;


	private DarkCheck _upnp;

	private TextBox _hostPw;

	private TextBox _joinPw;

	private Label _fwStatus;

	private Label _addrLan;

	private Label _addrPublic;

	private Label _lobbyHead;

	private Label _installLine;

	private Button _fwAdd;

	private Button _fwRemove;

	private Panel _lobbyRows;

	/// <summary>This PC's public address (for the invite link), found in the background.</summary>
	private string _publicIp;

	/// <summary>The screen's scale (DPI / 96), for controls made after the form has scaled.</summary>
	private float _k = 1f;

	// ---- Options page
	private DarkCheck _oMove;

	private DarkCheck _oBuild;

	private DarkCheck _oGhosts;

	private DarkCheck _oPings;

	private DarkCheck _oSound;

	private DarkCheck _oInfo;

	private NumericUpDown _oSecs;

	private ComboBox _oThreads;

	/// <summary>The thread counts offered for the multi-core simulation (0 = automatic).</summary>
	private static readonly int[] ThreadChoices = new int[6] { 0, 2, 3, 4, 6, 8 };

	// ---- Diagnostics page
	private DarkCheck _dCoop;

	private DarkCheck _dEnd;

	private DarkCheck _dCoopQuick;

	private DarkCheck _dCoopQuickNoResearch;

	private DarkCheck _dDump;

	private DarkCheck _dAuto;

	private DarkCheck _dPrivacy;

	/// <summary>0.20.0: which logs the bug report takes: a game's log folder (every player's logs) or the latest logs.</summary>
	private ComboBox _dLogSet;

	/// <summary>0.20.0: the bug report also takes the recordings (large; off by default, and off again after each report).</summary>
	private DarkCheck _dWithRuns;

	/// <summary>The player chose an entry in <see cref="_dLogSet"/> (until then the newest game is taken).</summary>
	private bool _logSetPicked;

	private NumericUpDown _dKeep;

	private ComboBox _dRec;

	private Label _dRuns;

	private Label _dOut;

	private TextBox _dLog;

	/// <summary>The launcher's firewall rule was removed this session (to explain ports still open through another rule).</summary>
	private bool _removedOnce;

	/// <summary>A lobby query is under way.</summary>
	private bool _querying;

	private const string GitHubUrl = "https://github.com/Tanaille/TABMultiplayer";

	/// <summary>The bug report being made anonymizes its text files (<see cref="Scrub"/>).</summary>
	private static bool _scrub;

	/// <summary>File types the bug report treats as text (and so anonymizes).</summary>
	private static readonly string[] TextTypes = new string[5] { ".log", ".txt", ".ini", ".csv", ".json" };

	/// <summary>The game folder chosen (it can be changed on the About page).</summary>
	public string GameDir => _gameDir;

	/// <summary>The game info the mod wrote (TABMP_gameinfo.txt), with the known themes and the usual save folder as defaults.</summary>
	private GameInfo LoadGameInfo()
	{
		GameInfo gameInfo = GameInfo.Load(_modDir);
		_themesFromGame = gameInfo.Themes.Count > 0;
		if (!_themesFromGame)
		{
			gameInfo.Themes = KnownThemes.Select(((int type, string name, int order) t) => (type: t.type, name: t.name, false, order: t.order, "")).ToList();
		}
		if (string.IsNullOrEmpty(gameInfo.SaveDir))
		{
			try
			{
				gameInfo.SaveDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "My Games", "They Are Billions", "Saves");
			}
			catch
			{
			}
		}
		return gameInfo;
	}

	/// <summary>Builds the Game setup page.</summary>
	private Panel BuildGameSetup()
	{
		_info = LoadGameInfo();
		Panel panel = Page("Game setup", null);
		Panel panel2 = Theme.CardPanel("Map settings", 28, 92, 712, 300);   // mc39: the map size, zombie and colony options have their own cards   // 0.16.0: taller for the map size row; 0.19.1: and the zombie row
		_gNew = Theme.Btn("New survival game", 16, 46, 200);
		_gLoad = Theme.Btn("Load a save", 224, 46, 200);
		_gHand = Theme.Btn("Choose in game", 432, 46, 200);
		Theme.Tip.SetToolTip(_gNew, "The game creates a new survival map with these settings by itself, as soon as it has started.");
		Theme.Tip.SetToolTip(_gLoad, "The game loads this save by itself, as soon as it has started.");
		Theme.Tip.SetToolTip(_gHand, "Start the game yourself in the game's menu: New Game > Multiplayer (choose the map, or host a saved game).");
		_gNew.Click += delegate
		{
			SetHostGame("new");
		};
		_gLoad.Click += delegate
		{
			SetHostGame("load");
		};
		_gHand.Click += delegate
		{
			SetHostGame("");
		};
		Button[] array = new Button[3] { _gNew, _gLoad, _gHand };
		foreach (Button value in array)
		{
			panel2.Controls.Add(value);
		}
		_gpNew = new Panel
		{
			Location = new Point(16, 88),
			Size = new Size(680, 196),
			BackColor = Theme.Card
		};
		_gpNew.Controls.Add(Theme.L("Game name (the save's name)", 0, 0, Theme.Small, Theme.Sub));
		_gName = Theme.Box(_s.NewName, 0, 18, 200);
		_gName.MaxLength = 16;
		_gName.TextChanged += delegate
		{
			_s.NewName = new string(_gName.Text.Where((char ch) => char.IsLetterOrDigit(ch) || ch == ' ').ToArray());
			UpdateHostGameSummary();
		};
		_gpNew.Controls.Add(Theme.L("Map", 216, 0, Theme.Small, Theme.Sub));
		_gTheme = Theme.Combo(216, 18, 260);
		_gTheme.SelectedIndexChanged += delegate
		{
			if (!_gLoading && _gTheme.SelectedIndex >= 0)
			{
				_s.NewTheme = _themeTypes[_gTheme.SelectedIndex];
				ThemeNote();
				UpdateHostGameSummary();
			}
		};
		_gpNew.Controls.Add(Theme.L("Duration", 492, 0, Theme.Small, Theme.Sub));
		_gDur = Theme.Combo(492, 18, 188);
		ComboBox.ObjectCollection items = _gDur.Items;
		object[] durationNames = SeedBook.DurationNames;
		items.AddRange(durationNames);
		_gDur.SelectedIndex = _s.NewDur;
		_gDur.SelectedIndexChanged += delegate
		{
			_s.NewDur = _gDur.SelectedIndex;
			UpdateHostGameSummary();
		};
		_gpNew.Controls.Add(Theme.L("Infected population", 0, 58, Theme.Small, Theme.Sub));
		_gPop = Theme.Combo(0, 76, 200);
		ComboBox.ObjectCollection items2 = _gPop.Items;
		durationNames = SeedBook.PopulationNames;
		items2.AddRange(durationNames);
		_gPop.SelectedIndex = _s.NewPop;
		_gPop.SelectedIndexChanged += delegate
		{
			_s.NewPop = _gPop.SelectedIndex;
			UpdateHostGameSummary();
		};
		_gpNew.Controls.Add(Theme.L("Seed", 216, 58, Theme.Small, Theme.Sub));
		_gSeed = Theme.Box(_s.NewSeed, 216, 76, 150);
		_gSeed.MaxLength = 11;
		_gSeed.TextChanged += delegate
		{
			_s.NewSeed = _gSeed.Text.Trim();
			_gSeed.BackColor = ((_s.NewSeed == "" || int.TryParse(_s.NewSeed, out var _)) ? Theme.Field : Color.FromArgb(80, 40, 40));
			UpdateHostGameSummary();
		};
		_gRandom = Theme.Check("Random seed (a new map)", _s.SeedRandom, 380, 78, 290);
		_gRandom.CheckedChanged += delegate
		{
			_s.SeedRandom = _gRandom.Checked;
			_gSeed.Enabled = !_gRandom.Checked;
			UpdateHostGameSummary();
		};
		_gSeed.Enabled = !_s.SeedRandom;
		Theme.Tip.SetToolTip(_gSeed, "A whole number (it can be negative). The same seed, map, duration and infected population make the same map.");
		// mc39: the map size and the zombie options in their own card (mostly for multi-colony, but any new map can use them)
		_gcSize = Theme.CardPanel("Map size and zombies", 28, 404, 712, 172);
		_gcSize.Controls.Add(Theme.L("Map size (area)", 16, 46, Theme.Small, Theme.Sub));
		_gSize = new TrackBar
		{
			Location = new Point(16, 64),
			Size = new Size(366, 30),
			Minimum = 4,
			Maximum = (int)(SeedBook.MaxMapScale * 4.0),
			SmallChange = 1,
			LargeChange = 1,   // 0.19.4: was 2, so clicking beside the thumb skipped x1.25 and x1.75
			TickFrequency = 1,
			TickStyle = TickStyle.BottomRight,
			BackColor = Theme.Card,
			Value = Math.Max(4, Math.Min((int)(SeedBook.MaxMapScale * 4.0), (int)Math.Round(_s.MapScale * 4.0)))
		};
		_gSizeText = Theme.L("", 396, 68, Theme.Body, Theme.Text, 300);
		_gSize.ValueChanged += delegate
		{
			_s.MapScale = _gSize.Value / 4.0;
			MapSizeNote();
			ZombieOptionsEnabled();
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gSize, "How much land the new map has, from x1 (the normal survival map) to x2 its area, in steps of x0.25.\nHow many zombies a larger map gets, and of which types, is set below.");
		_gcSize.Controls.Add(_gSize);
		_gcSize.Controls.Add(_gSizeText);
		MapSizeNote();
		// 0.19.1: zombies on maps larger than x1 (ZombieScale in the game).
		_gcSize.Controls.Add(Theme.L("Zombies on larger maps", 16, 106, Theme.Small, Theme.Sub));
		_gZSpread = Theme.Combo(16, 124, 232);
		_gZSpread.Items.AddRange(new object[3] { "Normal near colony, fewer far", "Normal total, spread evenly", "Normal density everywhere" });
		_gZSpread.SelectedIndex = Math.Max(0, Math.Min(2, _s.ZombieSpread));
		_gZSpread.SelectedIndexChanged += delegate
		{
			_s.ZombieSpread = _gZSpread.SelectedIndex;
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gZSpread, "How many zombies a map larger than x1 starts with (x1 is always the game's own).\nNormal near colony, fewer far: the normal density within a normal map's reach of the colony, thinning further out (x2: about 1.4x a normal map's zombies).\nNormal total, spread evenly: as many zombies as a normal map, spread thinner over the whole map.\nNormal density everywhere: the game's own behaviour (x2: about twice the zombies).");
		_gcSize.Controls.Add(Theme.L("Zombie types", 264, 106, Theme.Small, Theme.Sub));
		_gZTypes = Theme.Combo(264, 124, 200);
		_gZTypes.Items.AddRange(new object[2] { "Stretched with map size", "Normal distances" });
		_gZTypes.SelectedIndex = Math.Max(0, Math.Min(1, _s.ZombieTypes));
		_gZTypes.SelectedIndexChanged += delegate
		{
			_s.ZombieTypes = _gZTypes.SelectedIndex;
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gZTypes, "Where the stronger zombies start. The game puts medium, strong and powerful zombies beyond set distances from the colony.\nStretched with map size: those distances grow with the map, so the mix of zombie types is the same as on a normal map (with \"fewer far\" they grow with the number of zombies instead, as most of them stay near the colony).\nNormal distances: the game's own distances - most of a large map is then strong and powerful zombies.");
		_gcSize.Controls.Add(Theme.L("Villages, giants, mutants", 480, 106, Theme.Small, Theme.Sub));
		_gZExtras = Theme.Combo(480, 124, 216);
		_gZExtras.Items.AddRange(new object[2] { "More on larger maps", "Normal numbers" });
		_gZExtras.SelectedIndex = Math.Max(0, Math.Min(1, _s.ZombieExtras));
		_gZExtras.SelectedIndexChanged += delegate
		{
			_s.ZombieExtras = _gZExtras.SelectedIndex;
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gZExtras, "Doom villages, giants, mutants and ravens.\nMore on larger maps: their numbers grow with the map's area (x2: about twice as many).\nNormal numbers: the game's own numbers, spread over the larger map.");
		_gcSize.Controls.Add(_gZSpread);
		_gcSize.Controls.Add(_gZTypes);
		_gcSize.Controls.Add(_gZExtras);
		ZombieOptionsEnabled();
		panel.Controls.Add(_gcSize);
		// mc39: multi-colony in its own card - off: the game's own single colony
		_gcColony = Theme.CardPanel("Multi-colony", 28, 588, 712, 178);
		_gMulti = Theme.Check("Multi-colony: each player has their own colony", _s.MultiColony, 16, 48, 680);
		_gMulti.CheckedChanged += delegate
		{
			_s.MultiColony = _gMulti.Checked;
			ColonyOptionsEnabled();
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gMulti, "On: each player has their own command center, starting units, resources, research and mayors, on opposite sides of the map.\nA colony whose command center is overrun is out (its player can keep watching); the game is lost when every colony has fallen.\nOff: the game's own - one colony that every player builds and commands together.");
		_gcColony.Controls.Add(Theme.L("Colonies", 16, 86, Theme.Small, Theme.Sub));
		_gColonies = Theme.Combo(16, 104, 120);
		_gColonies.Items.AddRange(new object[1] { "2" });
		_gColonies.SelectedIndex = 0;
		Theme.Tip.SetToolTip(_gColonies, "How many colonies the map has (2 for now).");
		_gcColony.Controls.Add(Theme.L("Zombies between the colonies", 152, 86, Theme.Small, Theme.Sub));
		_gBand = Theme.Combo(152, 104, 200);
		_gBand.Items.AddRange(new object[6] { "None", "Half", "Normal", "1.5x", "Double", "Triple" });
		int num2 = Array.IndexOf(BandValues, _s.BandDensity);
		_gBand.SelectedIndex = ((num2 >= 0) ? num2 : 2);
		_gBand.SelectedIndexChanged += delegate
		{
			_s.BandDensity = BandValues[Math.Max(0, _gBand.SelectedIndex)];
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gBand, "The band of zombies on the line half-way between the colonies, at this many times its normal density.\nNone: no band - the colonies are only kept apart by the map's own zombies.");
		_gEven = Theme.Check("Even starts", _s.EvenStarts, 380, 106, 300);
		_gEven.CheckedChanged += delegate
		{
			_s.EvenStarts = _gEven.Checked;
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gEven, "Every colony starts the same: a clearing around its command center, and forest, stone and iron nearby\ntopped up to the game's own guarantees.");
		_gColExtras = Theme.Check("Villages, giants and mutants", _s.ColonyExtras, 380, 134, 300);
		_gColExtras.CheckedChanged += delegate
		{
			_s.ColonyExtras = _gColExtras.Checked;
			UpdateHostGameSummary();
		};
		Theme.Tip.SetToolTip(_gColExtras, "On: doom villages, giants, mutants and ravens as the game makes them (scaled on larger maps), kept away from the colonies.\nOff: none.");
		_gcColony.Controls.Add(_gMulti);
		_gcColony.Controls.Add(_gColonies);
		_gcColony.Controls.Add(_gBand);
		_gcColony.Controls.Add(_gEven);
		_gcColony.Controls.Add(_gColExtras);
		ColonyOptionsEnabled();
		panel.Controls.Add(_gcColony);
		_gThemeNote = Theme.L("", 0, 116, Theme.Small, Theme.Sub, 680);
		Control[] array2 = new Control[7] { _gName, _gTheme, _gDur, _gPop, _gSeed, _gRandom, _gThemeNote };
		foreach (Control value2 in array2)
		{
			_gpNew.Controls.Add(value2);
		}
		panel2.Controls.Add(_gpNew);
		_gpLoad = new Panel
		{
			Location = new Point(16, 88),
			Size = new Size(680, 196),
			BackColor = Theme.Card
		};
		_gSaves = new Panel
		{
			Location = new Point(0, 0),
			Size = new Size(680, 150),
			BackColor = Theme.Field,
			AutoScroll = true
		};
		_gSavesNote = Theme.L("", 0, 160, Theme.Small, Theme.Sub, 560);
		Button button = Theme.Btn("Refresh", 590, 156, 90, 28);
		button.Click += delegate
		{
			RefreshSaves();
		};
		_gpLoad.Controls.Add(_gSaves);
		_gpLoad.Controls.Add(_gSavesNote);
		_gpLoad.Controls.Add(button);
		panel2.Controls.Add(_gpLoad);
		_gpHand = new Panel
		{
			Location = new Point(16, 88),
			Size = new Size(680, 196),
			BackColor = Theme.Card
		};
		_gpHand.Controls.Add(Theme.L("When the game has started, start a new game or load a save in its menu, as usual. The other players join it at the start.", 0, 0, Theme.Body, Theme.Sub, 680));
		panel2.Controls.Add(_gpHand);
		panel.Controls.Add(panel2);
		Panel panel3 = Theme.CardPanel("Recent and favourite maps", 28, 778, 712, 244);
		_gSeeds = new Panel
		{
			Location = new Point(16, 46),
			Size = new Size(680, 140),
			BackColor = Theme.Field,
			AutoScroll = true
		};
		panel3.Controls.Add(_gSeeds);
		Button button2 = Theme.Btn("Use for my next game", 16, 196, 190);
		Button button3 = Theme.Btn("Favourite", 214, 196, 110);
		Button button4 = Theme.Btn("Rename...", 332, 196, 110);
		Button button5 = Theme.Btn("Copy seed", 450, 196, 110);
		Button button6 = Theme.Btn("Remove", 568, 196, 110);
		Theme.Tip.SetToolTip(button2, "Sets up a new survival game with this map (its seed, map, duration and infected population) for when you host.");
		Theme.Tip.SetToolTip(button3, "Favourites stay in the list; of the others only the last 10 games are kept.");
		Theme.Tip.SetToolTip(button4, "Give this map a name of your own.");
		Theme.Tip.SetToolTip(button5, "Copy the seed, e.g. to send it to a friend.");
		button2.Click += delegate
		{
			UseSeed();
		};
		button3.Click += delegate
		{
			if (_seedSel != null)
			{
				_seedSel.Favourite = !_seedSel.Favourite;
				SaveSeeds();
			}
		};
		button4.Click += delegate
		{
			if (_seedSel != null)
			{
				string text = Prompt("Name this map", "A name for this map (leave it empty for the game's name):", _seedSel.Label);
				if (text != null)
				{
					_seedSel.Label = text.Trim();
					SaveSeeds();
				}
			}
		};
		button5.Click += delegate
		{
			if (_seedSel != null)
			{
				try
				{
					Clipboard.SetText(_seedSel.Seed.ToString());
				}
				catch
				{
				}
			}
		};
		button6.Click += delegate
		{
			if (_seedSel != null)
			{
				_seeds.Remove(_seedSel);
				_seedSel = null;
				SaveSeeds();
			}
		};
		array2 = new Control[5] { button2, button3, button4, button5, button6 };
		foreach (Control value3 in array2)
		{
			panel3.Controls.Add(value3);
		}
		panel.Controls.Add(panel3);
		RefreshGameSetup();
		return panel;
	}

	/// <summary>Chooses what the host starts ("new", "load" or "" by hand) and shows its panel.</summary>
	private void SetHostGame(string what)
	{
		_s.HostGame = what;
		_gpNew.Visible = what == "new";
		_gpLoad.Visible = what == "load";
		_gpHand.Visible = what == "";
		(Button, bool)[] array = new(Button, bool)[3]
		{
			(_gNew, what == "new"),
			(_gLoad, what == "load"),
			(_gHand, what == "")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(Button, bool) tuple = array[i];
			Button item = tuple.Item1;
			bool item2 = tuple.Item2;
			item.BackColor = (item2 ? Theme.Accent : Theme.Field);
			item.ForeColor = (item2 ? Color.FromArgb(20, 20, 20) : Theme.Text);
			item.FlatAppearance.BorderColor = (item2 ? Theme.Accent : Theme.Border);
		}
		if (what == "load")
		{
			RefreshSaves();
		}
		// mc39: the map size, zombie and colony cards only apply to a new map
		ZombieOptionsEnabled();
		ColonyOptionsEnabled();
		UpdateHostGameSummary();
	}

	/// <summary>Refills the Game setup page from the game info and the settings.</summary>
	private void RefreshGameSetup()
	{
		_info = LoadGameInfo();
		_gLoading = true;
		_gTheme.Items.Clear();
		_themeTypes.Clear();
		foreach (var theme in _info.Themes)
		{
			_gTheme.Items.Add(theme.name + (theme.locked ? "  (locked)" : ""));
			_themeTypes.Add(theme.type);
		}
		int num = _themeTypes.IndexOf(_s.NewTheme);
		_gTheme.SelectedIndex = ((num >= 0) ? num : 0);
		_s.NewTheme = _themeTypes[_gTheme.SelectedIndex];
		_gLoading = false;
		ThemeNote();
		SetHostGame(_s.HostGame);
		LoadSeeds();
	}

	/// <summary>0.16.0: the text beside the map size slider.</summary>
	/// <summary>0.19.1: the zombie options only matter above x1.</summary>
	private void ZombieOptionsEnabled()
	{
		if (_gSize != null)
		{
			_gSize.Enabled = _s.HostGame == "new";
		}
		bool flag = _s.MapScale > 1.0 && _s.HostGame == "new";
		ComboBox[] array = new ComboBox[3] { _gZSpread, _gZTypes, _gZExtras };
		foreach (ComboBox comboBox in array)
		{
			if (comboBox != null)
			{
				comboBox.Enabled = flag;
			}
		}
	}

	/// <summary>mc38: the colony options only matter with 2 colonies.</summary>
	private void ColonyOptionsEnabled()
	{
		bool enabled = _s.MultiColony && _s.HostGame == "new";
		if (_gMulti != null)
		{
			_gMulti.Enabled = _s.HostGame == "new";
		}
		if (_gColonies != null)
		{
			_gColonies.Enabled = enabled;
		}
		if (_gBand != null)
		{
			_gBand.Enabled = enabled;
		}
		if (_gEven != null)
		{
			_gEven.Enabled = enabled;
		}
		if (_gColExtras != null)
		{
			_gColExtras.Enabled = enabled;
		}
	}

	private void MapSizeNote()
	{
		if (_gSizeText == null)
		{
			return;
		}
		_gSizeText.Text = SeedBook.MapSizeText(_s.MapScale) + ((_s.MapScale > 1.0) ? "" : "  -  normal");
	}

	/// <summary>The note under the theme list: the map's description, or that it is locked.</summary>
	private void ThemeNote()
	{
		if (!_themesFromGame)
		{
			_gThemeNote.Text = "Which maps your account has unlocked shows here once the game has run (a locked map isn't started).";
			_gThemeNote.ForeColor = Theme.Sub;
			return;
		}
		(int, string, bool, int, string) tuple = _info.Themes.FirstOrDefault(((int type, string name, bool locked, int order, string description) x) => x.type == _s.NewTheme);
		_gThemeNote.Text = (tuple.Item3 ? "This map is still locked on your account (the game unlocks it with a high enough score factor) - the game won't start it." : tuple.Item5);
		_gThemeNote.ForeColor = (tuple.Item3 ? Theme.Bad : Theme.Sub);
	}

	/// <summary>A theme's name (from the game info, the given fallback, or a short name).</summary>
	private string ThemeLabel(int type, string fallback = null)
	{
		string text = _info.Themes.FirstOrDefault(((int type, string name, bool locked, int order, string description) x) => x.type == type).name;
		if (text == null)
		{
			text = fallback;
			if (text == null)
			{
				if (type <= 0 || type >= FallbackThemes.Length)
				{
					return "map " + type;
				}
				text = "Map " + FallbackThemes[type];
			}
		}
		return text;
	}

	private string _gBandText()
	{
		int num = Array.IndexOf(BandValues, _s.BandDensity);
		return (num >= 0) ? new string[6] { "none", "half", "normal", "1.5x", "double", "triple" }[num] : ("x" + _s.BandDensity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
	}

	/// <summary>The line on the Play page saying what the host will start.</summary>
	private void UpdateHostGameSummary()
	{
		if (_hostGameSummary != null)
		{
			string text = ((_s.HostGame == "new") ? ("New survival: " + ThemeLabel(_s.NewTheme) + ", " + SeedBook.DurationText(SeedBook.Durations[_s.NewDur]) + ", " + SeedBook.PopulationNames[_s.NewPop] + ((_s.MapScale > 1.0) ? (", map x" + _s.MapScale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " (zombies: " + new string[3] { "fewer far", "normal total", "normal density" }[Math.Max(0, Math.Min(2, _s.ZombieSpread))] + ((_s.ZombieTypes == 0) ? ", types stretched" : ", normal type distances") + ((_s.ZombieExtras == 0) ? ", more villages/giants" : "") + ")") : "") + (_s.MultiColony ? (", 2 colonies (zombies between: " + _gBandText() + (_s.EvenStarts ? ", even starts" : "") + (_s.ColonyExtras ? "" : ", no villages/giants") + ")") : "") + ", " + ((_s.SeedRandom || _s.NewSeed == "") ? "random seed" : ("seed " + _s.NewSeed))) : ((!(_s.HostGame == "load")) ? "Start or load a game yourself in the game" : (string.IsNullOrEmpty(_s.HostSave) ? "Load a save - none picked yet" : ("Load the save \"" + _s.HostSave + "\""))));
			_hostGameSummary.Text = text;
			Theme.Tip.SetToolTip(_hostGameSummary, text);
			_hostGameSummary.ForeColor = ((_s.HostGame == "load" && string.IsNullOrEmpty(_s.HostSave)) ? Theme.Warn : Theme.Text);
		}
	}

	/// <summary>Lists the saves in the game's save folder (not the mod's own TABMP_ saves), newest first; a click picks one.</summary>
	private void RefreshSaves()
	{
		_gSaves.Controls.Clear();
		string saveDir = _info.SaveDir;
		if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
		{
			_gSavesNote.Text = "No save folder yet (" + saveDir + ") - the game makes it with your first save.";
			_gSavesNote.ForeColor = Theme.Warn;
			return;
		}
		List<FileInfo> list = (from f in new DirectoryInfo(saveDir).GetFiles("*.zxsav")
			where !f.Name.StartsWith("TABMP_", StringComparison.OrdinalIgnoreCase)
			orderby f.LastWriteTime descending
			select f).ToList();
		_gSavesNote.Text = ((list.Count == 0) ? ("No saves in " + saveDir) : $"{list.Count} saves in {saveDir}");
		_gSavesNote.ForeColor = Theme.Sub;
		int num = 0;
		foreach (FileInfo item in list)
		{
			string name = Path.GetFileNameWithoutExtension(item.Name);
			bool selected = string.Equals(name, _s.HostSave, StringComparison.OrdinalIgnoreCase);
			Panel panel = Row(num, selected);
			panel.Controls.Add(RowLabel(name, 8, 4, Theme.Bold, Theme.Text, 400, panel));
			panel.Controls.Add(RowLabel(item.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), 470, 5, Theme.Small, Theme.Sub, 180, panel));
			EventHandler h = delegate
			{
				_s.HostSave = name;
				RefreshSaves();
				UpdateHostGameSummary();
			};
			Click(panel, h);
			_gSaves.Controls.Add(panel);
			num += 28;
		}
	}

	/// <summary>Loads the map list (trimmed to its maximum) and shows it.</summary>
	private void LoadSeeds()
	{
		_seeds = SeedBook.Trim(SeedBook.Load(_modDir));
		if (_seedSel != null)
		{
			_seedSel = _seeds.FirstOrDefault((SeedEntry x) => x.SameMap(_seedSel));
		}
		DrawSeeds();
	}

	/// <summary>Saves the map list.</summary>
	private void SaveSeeds()
	{
		SeedBook.Save(_modDir, _seeds);
		LoadSeeds();
	}

	/// <summary>Shows the map list, favourites first then newest: each map with its theme, duration, population and seed; a click selects it, the star marks a favourite.</summary>
	private void DrawSeeds()
	{
		_gSeeds.Controls.Clear();
		if (_seeds.Count == 0)
		{
			_gSeeds.Controls.Add(Theme.L("No maps yet: every co-op game you play (host or not) is added here.", S(8), S(8), Theme.Body, Theme.Sub, S(660)));
			return;
		}
		int num = 0;
		foreach (SeedEntry item in from x in _seeds
			orderby x.Favourite descending, x.When descending
			select x)
		{
			SeedEntry entry = item;
			bool selected = _seedSel != null && _seedSel.SameMap(item);
			Panel panel = Row(num, selected, 40);
			Label label = RowLabel(item.Favourite ? "★" : "☆", 8, 9, new Font("Segoe UI Symbol", 12f), item.Favourite ? Theme.Accent : Theme.Sub, 24, panel);
			label.Cursor = Cursors.Hand;
			label.Click += delegate
			{
				entry.Favourite = !entry.Favourite;
				_seedSel = entry;
				SaveSeeds();
			};
			panel.Controls.Add(label);
			panel.Controls.Add(RowLabel(item.Title, 38, 3, Theme.Bold, Theme.Text, 420, panel));
			string text = (string.IsNullOrEmpty(item.ThemeName) ? ThemeLabel(item.Theme) : item.ThemeName);
			panel.Controls.Add(RowLabel($"{text}  ·  {SeedBook.DurationText(item.Duration)}  ·  {SeedBook.PopulationText(item.Population)}" + ((item.Cells != SeedBook.VanillaCells) ? ("  ·  map x" + SeedBook.ScaleForCells(item.Cells).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)) : "") + $"  ·  seed {item.Seed}", 38, 21, Theme.Small, Theme.Sub, 480, panel));
			panel.Controls.Add(RowLabel(item.When.ToString("yyyy-MM-dd HH:mm"), 530, 12, Theme.Small, Theme.Sub, 140, panel));
			Click(panel, delegate
			{
				_seedSel = entry;
				DrawSeeds();
			});
			_gSeeds.Controls.Add(panel);
			num += 42;
		}
	}

	/// <summary>Sets up a new game with the selected map's theme, duration, population and seed.</summary>
	private void UseSeed()
	{
		if (_seedSel == null)
		{
			MessageBox.Show(this, "Pick a map in the list first.", "TABMP");
			return;
		}
		SeedEntry seedSel = _seedSel;
		_s.NewTheme = seedSel.Theme;
		_s.NewDur = SeedBook.DurationIndex(seedSel.Duration);
		_s.NewPop = SeedBook.PopulationIndex(seedSel.Population);
		_s.MapScale = SeedBook.ScaleForCells(seedSel.Cells);
		if (_gSize != null)
		{
			_gSize.Value = Math.Max(4, Math.Min((int)(SeedBook.MaxMapScale * 4.0), (int)Math.Round(_s.MapScale * 4.0)));
		}
		ZombieOptionsEnabled();
		_s.NewSeed = seedSel.Seed.ToString();
		_s.SeedRandom = false;
		_gSeed.Text = _s.NewSeed;
		_gRandom.Checked = false;
		_gSeed.Enabled = true;
		_gDur.SelectedIndex = _s.NewDur;
		_gPop.SelectedIndex = _s.NewPop;
		int num = _themeTypes.IndexOf(seedSel.Theme);
		if (num >= 0)
		{
			_gTheme.SelectedIndex = num;
		}
		SetHostGame("new");
		SaveSettings();
	}

	/// <summary>Copies an invite link (public and LAN addresses, port, password, host name) to the clipboard.</summary>
	private void CopyInvite(Button b)
	{
		Invite invite = new Invite
		{
			Port = (int)_port.Value,
			Password = _s.HostPassword,
			Host = _s.Name
		};
		if (!string.IsNullOrEmpty(_publicIp))
		{
			invite.Addresses.Add(_publicIp);
		}
		if (!_s.InviteNoLan)
		{
			invite.Addresses.AddRange(LanAddresses().Take(2));
		}
		if (invite.Addresses.Count == 0)
		{
			MessageBox.Show(this, _s.InviteNoLan ? "No internet address to put in the invite yet (it's still being found, or there's no internet connection). Untick \"Leave out my LAN address\" to invite players on your own network." : "No address to put in the invite (no network?).", "TABMP");
			return;
		}
		try
		{
			Clipboard.SetText(invite.ToLink());
		}
		catch
		{
			return;
		}
		b.Text = "Copied";
		Timer t = new Timer
		{
			Interval = 1500
		};
		t.Tick += delegate
		{
			b.Text = "Copy invite link";
			t.Dispose();
		};
		t.Start();
	}

	/// <summary>
	/// Fills the Join page from an invite. With several addresses, each is asked for the status in the background (LAN
	/// addresses first) and the first that answers is used.
	/// </summary>
	private void ApplyInvite(Invite inv)
	{
		if (_applyingInvite)
		{
			return;
		}
		_applyingInvite = true;
		try
		{
			_s.Hosting = false;
			UpdateHostJoin();
			Show("play");
			_joinPort.Value = Math.Max(_joinPort.Minimum, Math.Min(_joinPort.Maximum, inv.Port));
			// 0.14.9: a port box the user had emptied keeps its old Value, so setting the same Value didn't redraw the
			// number and the box stayed empty; the text is set explicitly.
			_joinPort.Text = _joinPort.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
			_joinPw.Text = inv.Password;
			_joinAddr.SelectedIndex = -1;
			_joinAddr.Text = inv.Addresses[0];
			_lobbyHead.Text = "Invite" + ((inv.Host != "") ? (" from " + inv.Host) : "") + ": finding which address answers...";
			_lobbyHead.ForeColor = Theme.Sub;
		}
		finally
		{
			_applyingInvite = false;
		}
		if (inv.Addresses.Count < 2)
		{
			QueryLobby(userAsked: true);
			return;
		}
		Task.Run(delegate
		{
			foreach (string a in inv.Addresses.OrderBy((string x) => (!x.StartsWith("192.168.") && !x.StartsWith("10.") && !x.StartsWith("172.")) ? 1 : 0))
			{
				if (StatusServer.Query(a, inv.Port, 1500, out var _) != null)
				{
					try
					{
						BeginInvoke((Action)delegate
						{
							_applyingInvite = true;
							_joinAddr.SelectedIndex = -1;
							_joinAddr.Text = a;
							_applyingInvite = false;
							QueryLobby(userAsked: true);
						});
						return;
					}
					catch
					{
						return;
					}
				}
			}
			try
			{
				BeginInvoke((Action)delegate
				{
					QueryLobby(userAsked: true);
				});
			}
			catch
			{
			}
		});
	}

	/// <summary>Asks GitHub for the latest release in the background and shows whether it is newer.</summary>
	private void CheckForUpdate(bool userAsked)
	{
		if (_updStatus != null)
		{
			_updStatus.Text = "Asking GitHub...";
			_updStatus.ForeColor = Theme.Sub;
		}
		Task.Run(delegate
		{
			string why;
			Updater.Release r = Updater.Latest(out why);
			try
			{
				BeginInvoke((Action)delegate
				{
					bool flag = Updater.IsNewer(r);
					_update = (flag ? r : null);
					_updLabel.Text = (flag ? ("TABMP " + r.Version.ToString(3) + " is available") : "");
					Label updLabel = _updLabel;
					bool visible = (_updInstall.Visible = flag);
					updLabel.Visible = visible;
					if (flag)
					{
						Theme.Tip.SetToolTip(_updLabel, (r.Name ?? r.Tag) + "\n" + ((r.Notes.Length > 600) ? (r.Notes.Substring(0, 600) + "...") : r.Notes));
					}
					if (_updStatus != null)
					{
						_updStatus.Text = ((r == null) ? ("Couldn't check: " + why) : (flag ? (r.Version.ToString(3) + " is available") : ("Up to date (" + TABMP.ModInfo.Version + ")")));
						_updStatus.ForeColor = ((r == null) ? Theme.Warn : (flag ? Theme.Accent : Theme.Good));
					}
				});
			}
			catch
			{
			}
		});
	}

	/// <summary>Installs the newer release (<see cref="Updater.Install"/>) and restarts the launcher.</summary>
	private void InstallUpdate()
	{
		Updater.Release r = _update;
		if (r == null || MessageBox.Show(this, "Install TABMP " + r.Version.ToString(3) + "?\n\nThe launcher downloads it from GitHub, checks it, replaces its files (your settings, logs, recordings and maps stay) and restarts. Every player needs the same version.\n\nRelease page: " + r.Page, "TABMP - update", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
		{
			return;
		}
		SaveSettings();
		_updInstall.Enabled = false;
		Task.Run(delegate
		{
			string err;
			try
			{
				err = Updater.Install(r, _modDir, () => (DialogResult)Invoke((Func<DialogResult>)(() => MessageBox.Show(this, "This release publishes no checksum, so the download can't be checked. Install it anyway?", "TABMP - update", MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation))) == DialogResult.Yes, delegate(string msg)
				{
					BeginInvoke((Action)delegate
					{
						_updLabel.Text = msg;
					});
				});
			}
			catch (Exception ex)
			{
				err = (ex.InnerException ?? ex).Message;
			}
			BeginInvoke((Action)delegate
			{
				if (err != null)
				{
					_updInstall.Enabled = true;
					_updLabel.Text = "TABMP " + r.Version.ToString(3) + " is available";
					MessageBox.Show(this, "The update wasn't installed: " + err, "TABMP - update", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				}
				else
				{
					try
					{
						// The update can rename the launcher: start whichever is now in the mod folder.
						Process.Start(new ProcessStartInfo(TABMP.ModInfo.LauncherPath(_modDir))
						{
							UseShellExecute = false,
							WorkingDirectory = _modDir
						});
					}
					catch
					{
					}
					Close();
				}
			});
		});
	}

	/// <summary>Tries to open the host port with UPnP (and closes it again), showing the result; logged to TABMP_upnp_test.log.</summary>
	private void TestUpnp(Button b)
	{
		if (!b.Enabled)
		{
			return;
		}
		int port = (int)_port.Value;
		if (!_upnpLog)
		{
			_upnpLog = true;
			try
			{
				Log.Init(LogDir.File(_modDir, "TABMP_upnp_test.log"));
			}
			catch
			{
			}
		}
		Log.Info($"UPnP test from the launcher: port {port}");
		b.Enabled = false;
		b.Text = "Testing...";
		Upnp.OpenAsync(port);
		Timer t = new Timer
		{
			Interval = 250
		};
		t.Tick += delegate
		{
			if (Upnp.Done)
			{
				t.Stop();
				t.Dispose();
				bool ok = Upnp.Ok;
				string status = Upnp.Status;
				Task.Run(delegate
				{
					try
					{
						Upnp.Close();
					}
					catch
					{
					}
				}).ContinueWith((Task _) => BeginInvoke((Action)delegate
				{
					b.Enabled = true;
					b.Text = "Test UPnP";
					MessageBox.Show(this, ok ? $"UPnP works.\n\nThe router forwarded port {port} to this PC: {status}.\n\nThe test forwarding has been removed again; with UPnP ticked, hosting opens it by itself." : $"UPnP didn't work: {status}.\n\nCheck that UPnP is turned on in the router, or forward port {port} (TCP) to this PC by hand. Details: logs\\TABMP_upnp_test.log", "TABMP - UPnP test", MessageBoxButtons.OK, ok ? MessageBoxIcon.Asterisk : MessageBoxIcon.Exclamation);
				}));
			}
		};
		t.Start();
	}

	/// <summary>A clickable list row (highlighted when selected), scaled by hand.</summary>
	private Panel Row(int y, bool selected, int h = 26)
	{
		return new Panel
		{
			Location = new Point(0, S(y)),
			Size = new Size(S(660), S(h)),
			BackColor = (selected ? Color.FromArgb(70, 56, 30) : Theme.Field),
			Cursor = Cursors.Hand
		};
	}

	/// <summary>A one-line label in a row, cut with an ellipsis.</summary>
	private Label RowLabel(string text, int x, int y, Font f, Color c, int w, Panel row)
	{
		Label label = Theme.L(text, S(x), S(y), f, c, S(w));
		label.AutoSize = false;
		label.MaximumSize = Size.Empty;
		label.Size = new Size(S(w), S((f.Height > 20) ? 24 : 18));
		label.AutoEllipsis = true;
		return label;
	}

	/// <summary>Makes a whole row clickable; a one-character hand-cursor label (the favourite star) keeps its own action.</summary>
	private new static void Click(Panel row, EventHandler h)
	{
		row.Click += h;
		foreach (Control control in row.Controls)
		{
			if (!(control is Label label) || !(label.Cursor == Cursors.Hand) || label.Text.Length != 1)
			{
				control.Click += h;
			}
		}
	}

	/// <summary>A small dark text-input dialog (up to 40 characters); null if cancelled.</summary>
	private string Prompt(string title, string text, string value)
	{
		Form f = new Form
		{
			Text = title,
			FormBorderStyle = FormBorderStyle.FixedDialog,
			StartPosition = FormStartPosition.CenterParent,
			MinimizeBox = false,
			MaximizeBox = false,
			ClientSize = new Size(S(420), S(130)),
			BackColor = Theme.Bg,
			ForeColor = Theme.Text,
			Font = Theme.Body,
			ShowInTaskbar = false
		};
		try
		{
			f.HandleCreated += delegate
			{
				Theme.DarkTitleBar(f.Handle);
			};
			f.Controls.Add(Theme.L(text, S(14), S(12), Theme.Body, Theme.Sub, S(392)));
			TextBox textBox = Theme.Box(value ?? "", S(14), S(46), S(392));
			textBox.MaxLength = 40;
			Button button = Theme.Btn("OK", S(222), S(86), S(90), S(30));
			Button button2 = Theme.Btn("Cancel", S(316), S(86), S(90), S(30));
			button.DialogResult = DialogResult.OK;
			button2.DialogResult = DialogResult.Cancel;
			f.AcceptButton = button;
			f.CancelButton = button2;
			f.Controls.Add(textBox);
			f.Controls.Add(button);
			f.Controls.Add(button2);
			return (f.ShowDialog(this) == DialogResult.OK) ? textBox.Text : null;
		}
		finally
		{
			if (f != null)
			{
				((IDisposable)f).Dispose();
			}
		}
	}

	/// <summary>Scales a 96-dpi layout value to the screen.</summary>
	private int S(int v)
	{
		return (int)Math.Round((float)v * _k);
	}

	/// <summary>
	/// Builds the window: loads the settings, registers the tabmp:// link type, removes files left by an update, builds
	/// the pages, then (when shown) applies a pending invite, checks for updates and cleans old runs.
	/// </summary>
	public MainForm(Config cfg, string modDir, string gameDir)
	{
		_cfg = cfg;
		_modDir = modDir;
		_gameDir = gameDir;
		_exe = Assembly.GetExecutingAssembly().Location;
		_settingsPath = Path.Combine(modDir, "TABMP_launcher.ini");
		_s = LauncherSettings.Load(_settingsPath);
		_s.Engine = "woven";
		Text = (TABMP.ModInfo.ProductName + " " + TABMP.ModInfo.Version);
		Invite.RegisterLinkType(_exe);
		Updater.CleanOld(modDir);
		SuspendLayout();
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		base.FormBorderStyle = FormBorderStyle.FixedSingle;
		base.MaximizeBox = false;
		base.StartPosition = FormStartPosition.CenterScreen;
		base.ClientSize = new Size(980, 744);
		BackColor = Theme.Bg;
		ForeColor = Theme.Text;
		Font = Theme.Body;
		try
		{
			using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TABMP.Launcher.app.ico");
			base.Icon = new Icon(stream);
		}
		catch
		{
		}
		Panel panel = new Panel
		{
			Dock = DockStyle.Left,
			Width = 210,
			BackColor = Theme.Nav
		};
		PictureBox pictureBox = new PictureBox
		{
			Location = new Point(10, 14),
			Size = new Size(190, 96),
			SizeMode = PictureBoxSizeMode.Zoom,
			BackColor = Color.Transparent
		};
		try
		{
			using Stream stream2 = Assembly.GetExecutingAssembly().GetManifestResourceStream("TABMP.Launcher.logo.png");
			pictureBox.Image = new Bitmap(Image.FromStream(stream2));
		}
		catch
		{
		}
		panel.Controls.Add(pictureBox);
		int num = 120;
		(string, string)[] array = new(string, string)[5]
		{
			("play", "Play"),
			("game", "Game setup"),
			("options", "Game options"),
			("diag", "Diagnostics"),
			("about", "About / install")
		};
		for (int j = 0; j < array.Length; j++)
		{
			(string, string) tuple = array[j];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			Button button = new Button
			{
				Text = "   " + item2,
				Location = new Point(0, num),
				Size = new Size(210, 44),
				FlatStyle = FlatStyle.Flat,
				TextAlign = ContentAlignment.MiddleLeft,
				ForeColor = Theme.Text,
				BackColor = Theme.Nav,
				Font = Theme.Bold,
				Cursor = Cursors.Hand
			};
			button.FlatAppearance.BorderSize = 0;
			button.FlatAppearance.MouseOverBackColor = Color.FromArgb(32, 34, 40);
			string i = item;
			button.Click += delegate
			{
				Show(i);
			};
			panel.Controls.Add(button);
			_nav[item] = button;
			num += 46;
		}
		panel.Controls.Add(Theme.L(("TABMP " + TABMP.ModInfo.Version + "  ·  protocol ") + 10, 22, 712, Theme.Small, Theme.Sub));
		_updLabel = Theme.L("", 22, 616, Theme.Small, Theme.Accent, 170);
		_updInstall = Theme.Btn("Install update", 22, 652, 120, 28);
		_updInstall.Click += delegate
		{
			InstallUpdate();
		};
		_updLabel.Visible = (_updInstall.Visible = false);
		panel.Controls.Add(_updLabel);
		panel.Controls.Add(_updInstall);
		_content.Dock = DockStyle.Fill;
		_content.BackColor = Theme.Bg;
		base.Controls.Add(_content);
		base.Controls.Add(panel);
		_pages["play"] = BuildPlay();
		_pages["game"] = BuildGameSetup();
		ShiftUp(_pages["game"], 22);   // 0.14.8: no subtitle
		_pages["options"] = BuildOptions();
		_pages["diag"] = BuildDiagnostics();
		ShiftUp(_pages["diag"], 22);   // 0.14.8: no subtitle
		_pages["about"] = BuildAbout();
		foreach (Panel value in _pages.Values)
		{
			value.Dock = DockStyle.Fill;
			value.Visible = false;
			_content.Controls.Add(value);
		}
		ResumeLayout(performLayout: false);
		PerformLayout();
		try
		{
			using Graphics graphics = CreateGraphics();
			_k = graphics.DpiX / 96f;
		}
		catch
		{
		}
		Show("play");
		FetchPublicIp();
		_timer.Tick += delegate
		{
			if (_pages["play"].Visible && !_s.Hosting)
			{
				QueryLobby(userAsked: false);
			}
		};
		_timer.Start();
		base.FormClosing += delegate
		{
			SaveSettings();
		};
		base.Shown += delegate
		{
			Button[] array2 = new Button[2] { _bHost, _bJoin };
			foreach (Button button2 in array2)
			{
				button2.Top = _name.Bottom - button2.Height;
			}
		};
		base.Shown += delegate
		{
			_name.SelectionStart = _name.TextLength;
			_name.SelectionLength = 0;
			base.ActiveControl = null;
		};
		base.Shown += delegate
		{
			if (PendingInvite != null)
			{
				Invite pendingInvite = PendingInvite;
				PendingInvite = null;
				ApplyInvite(pendingInvite);
			}
			if (_s.CheckUpdates)
			{
				CheckForUpdate(userAsked: false);
			}
		};
		if (!_s.AutoClean)
		{
			return;
		}
		Task.Run(delegate
		{
			try
			{
				CleanRuns(_s.KeepRuns);
			}
			catch
			{
			}
		});
	}

	/// <summary>Dark title bar.</summary>
	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		Theme.DarkTitleBar(base.Handle);
	}

	/// <summary>Shows a page and refreshes what it shows (firewall or lobby, game setup, runs).</summary>
	private void Show(string key)
	{
		foreach (KeyValuePair<string, Panel> page in _pages)
		{
			page.Value.Visible = page.Key == key;
		}
		foreach (KeyValuePair<string, Button> item in _nav)
		{
			item.Value.BackColor = ((item.Key == key) ? Color.FromArgb(38, 40, 47) : Theme.Nav);
			item.Value.ForeColor = ((item.Key == key) ? Theme.Accent : Theme.Text);
		}
		if (key == "play")
		{
			UpdateHostJoin();
			if (_s.Hosting)
			{
				CheckFirewall();
			}
			else
			{
				QueryLobby(userAsked: false);
			}
			UpdateHostGameSummary();
		}
		if (key == "game")
		{
			RefreshGameSetup();
		}
		if (key == "diag")
		{
			RefreshRuns();
		}
	}

	/// <summary>A page with its title and subtitle.</summary>
	private Panel Page(string title, string sub)
	{
		Panel panel = new Panel
		{
			BackColor = Theme.Bg,
			AutoScroll = true
		};
		panel.Controls.Add(Theme.L(title, 28, 20, Theme.H1));
		if (sub != null)
		{
			panel.Controls.Add(Theme.L(sub, 30, 58, Theme.Body, Theme.Sub, 712));
		}
		return panel;
	}

	/// <summary>Builds the Play page.</summary>
	private Panel BuildPlay()
	{
		Panel panel = Page("Play", "Host a co-op game or join one.");
		Panel panel2 = Theme.CardPanel("You", 28, 92, 340, 96);
		panel2.Controls.Add(Theme.L("In-game name", 16, 46, Theme.Small, Theme.Sub));
		_name = Theme.Box(_s.Name, 16, 64, 306);
		_name.MaxLength = 24;
		panel2.Controls.Add(_name);
		panel.Controls.Add(panel2);
		Panel panel3 = Theme.CardPanel("Game", 380, 92, 360, 96);
		_bHost = Theme.Btn("Host a game", 16, 48, 160, 34);
		_bJoin = Theme.Btn("Join a game", 184, 48, 160, 34);
		_bHost.Click += delegate
		{
			_s.Hosting = true;
			UpdateHostJoin();
			CheckFirewall();
		};
		_bJoin.Click += delegate
		{
			_s.Hosting = false;
			UpdateHostJoin();
			QueryLobby(userAsked: false);
		};
		panel3.Controls.Add(_bHost);
		panel3.Controls.Add(_bJoin);
		panel.Controls.Add(panel3);
		_hostPanel = Theme.CardPanel("Host settings", 28, 200, 712, 322);
		Panel hp = _hostPanel;
		hp.Controls.Add(Theme.L("Players", 16, 46, Theme.Small, Theme.Sub));
		_players = Theme.Combo(16, 64, 180);
		_players.Items.Add("2 players (recommended)");
		for (int i = 3; i <= 8; i++)
		{
			_players.Items.Add($"{i} players (3+ player mode)");
		}
		_players.SelectedIndex = Math.Max(0, Math.Min(6, _s.Players - 2));
		Theme.Tip.SetToolTip(_players, "2 players: the proven 2-player mode. 3-8 players: orders go through the host, and the game runs at the slowest PC's pace.");
		hp.Controls.Add(_players);
		hp.Controls.Add(Theme.L("Port", 212, 46, Theme.Small, Theme.Sub));
		_port = Theme.Num(_s.Port, 1025, 65000, 212, 64);
		_port.ValueChanged += delegate
		{
			CheckFirewall();
		};
		Theme.Tip.SetToolTip(_port, "The port the other players connect to - the only one to forward on your router (TCP).");
		hp.Controls.Add(_port);
		hp.Controls.Add(Theme.L("Connection", 318, 46, Theme.Small, Theme.Sub));
		_delay = Theme.Combo(318, 64, 190);
		_delay.Items.AddRange(new object[4] { "Automatic input delay", "LAN (100 ms input delay)", "Internet (200 ms)", "Long distance (300 ms)" });
		_delay.SelectedIndex = ((_s.Delay > 0) ? ((_s.Delay >= 9) ? 3 : ((_s.Delay < 6) ? 1 : 2)) : 0);
		Theme.Tip.SetToolTip(_delay, "How long commands wait before they run on every PC. Automatic: each PC adjusts its own, in 33 ms steps (67-400 ms), to the connection. The fixed ones: larger is smoother when the players are far apart.");
		hp.Controls.Add(_delay);
		hp.Controls.Add(Theme.L("Game password (optional)", 524, 46, Theme.Small, Theme.Sub, 172));
		_hostPw = Theme.Box(_s.HostPassword, 524, 64, 172);
		_hostPw.MaxLength = 64;
		_hostPw.TextChanged += delegate
		{
			_s.HostPassword = _hostPw.Text;
		};
		Theme.Tip.SetToolTip(_hostPw, "Only players who type the same password can join. It never goes over the network (each side proves it knows it). Empty = anyone with TABMP who knows your address can join.");
		hp.Controls.Add(_hostPw);
		hp.Controls.Add(Theme.L("Game", 16, 104, Theme.Small, Theme.Sub));
		_hostGameSummary = new Label
		{
			Location = new Point(16, 122),
			Size = new Size(570, 20),
			AutoSize = false,
			AutoEllipsis = true,
			Font = Theme.Body,
			ForeColor = Theme.Text,
			BackColor = Color.Transparent
		};
		Button button = Theme.Btn("Change...", 606, 116, 90, 28);
		button.Click += delegate
		{
			Show("game");
		};
		Theme.Tip.SetToolTip(button, "Choose the map and settings, a save, or to start the game by hand (Game setup).");
		hp.Controls.Add(_hostGameSummary);
		hp.Controls.Add(button);
		hp.Controls.Add(new Panel
		{
			Location = new Point(16, 156),
			Size = new Size(680, 1),
			BackColor = Theme.Border
		});
		hp.Controls.Add(new Panel
		{
			Location = new Point(356, 168),
			Size = new Size(1, 136),
			BackColor = Theme.Border
		});
		hp.Controls.Add(Theme.L("Your address", 16, 166, Theme.Small, Theme.Sub, 200));
		// 0.14.9: the invite button sits under the addresses (where the resync checkbox was), not in the card's header.
		Button inviteBtn = Theme.Btn("Copy invite link", 16, 262, 150, 32);
		Theme.Tip.SetToolTip(inviteBtn, "Copies an invite link with your addresses, the port and the game password. Your friend pastes it into the launcher's host address box (or clicks it) and everything is filled in. Whoever has the link can join.");
		inviteBtn.Click += delegate
		{
			CopyInvite(inviteBtn);
		};
		hp.Controls.Add(inviteBtn);
		// 0.20.2 (a player's request): the invite link without this PC's LAN address.
		DarkCheck inviteNoLan = Theme.Check("Leave out my LAN address", _s.InviteNoLan, 176, 268, 172);
		inviteNoLan.CheckedChanged += delegate
		{
			_s.InviteNoLan = inviteNoLan.Checked;
		};
		Theme.Tip.SetToolTip(inviteNoLan, "The invite link then carries only your internet address, not your local (LAN) address. Players on your own network then need the LAN address typed in by hand.");
		hp.Controls.Add(inviteNoLan);
		hp.Controls.Add(Theme.L("Internet:", 16, 190, Theme.Body, Theme.Sub));
		_addrPublic = Theme.L("finding out...", 90, 190, Theme.Bold, Theme.Text, 196);
		Button copyPub = Theme.Btn("Copy", 290, 185, 56, 27);
		copyPub.Click += delegate
		{
			Copy(_publicIp, copyPub);
		};
		Theme.Tip.SetToolTip(copyPub, "Copy the internet address. Players outside your home network use it (the port must be open: UPnP or forwarding).");
		hp.Controls.Add(Theme.L("LAN:", 16, 224, Theme.Body, Theme.Sub));
		List<string> list = LanAddresses().ToList();
		_addrLan = Theme.L((list.Count == 0) ? "none found" : list[0], 90, 224, Theme.Bold, Theme.Text, 196);
		if (list.Count > 1)
		{
			Theme.Tip.SetToolTip(_addrLan, "All local addresses: " + string.Join(", ", list));
		}
		Button copyLan = Theme.Btn("Copy", 290, 219, 56, 27);
		copyLan.Click += delegate
		{
			Copy(LanAddresses().FirstOrDefault(), copyLan);
		};
		Theme.Tip.SetToolTip(copyLan, "Copy the local address. Players on the same network (home, LAN party) use it.");
		Control[] array = new Control[4] { _addrPublic, copyPub, _addrLan, copyLan };
		foreach (Control value in array)
		{
			hp.Controls.Add(value);
		}
		Panel panel4 = Sub("Router", 166, 62);
		_upnp = Theme.Check("Open the port with UPnP", _s.Upnp, 12, 30, 180);
		_upnp.CheckedChanged += delegate
		{
			_s.Upnp = _upnp.Checked;
		};
		Theme.Tip.SetToolTip(_upnp, "Open the port on the router automatically (UPnP): the router forwards the port to this PC while you host, and the forwarding is removed when the game ends. Needs UPnP turned on in the router; the game says whether it worked.");
		Button testUpnp = Theme.Btn("Test UPnP", 200, 24, 112, 28);
		Theme.Tip.SetToolTip(testUpnp, "Asks the router to forward the port to this PC right now, says whether it worked, and removes the forwarding again. Details in logs\\TABMP_upnp_test.log.");
		testUpnp.Click += delegate
		{
			TestUpnp(testUpnp);
		};
		panel4.Controls.Add(_upnp);
		panel4.Controls.Add(testUpnp);
		Panel panel5 = Sub("Windows firewall", 238, 74);
		_fwStatus = new Label
		{
			Text = "Checking...",
			Location = new Point(12, 26),
			Size = new Size(180, 44),
			AutoSize = false,
			AutoEllipsis = false,
			Font = Theme.Small,
			ForeColor = Theme.Sub,
			BackColor = Color.Transparent
		};
		_fwAdd = Theme.Btn("Add rule", 200, 30, 112, 28);
		_fwRemove = Theme.Btn("Remove rule", 200, 30, 112, 28);
		Theme.Tip.SetToolTip(_fwAdd, "Adds a Windows firewall rule that lets the other players connect to the port (TCP). Asks for admin rights.");
		Theme.Tip.SetToolTip(_fwRemove, "Removes the firewall rule this launcher added. Asks for admin rights.");
		_fwAdd.Click += delegate
		{
			Theme.Tip.SetToolTip(_fwStatus, null);
			_fwStatus.Text = "Waiting for the Windows admin prompt...";
			_fwStatus.ForeColor = Theme.Warn;
			Refresh();
			Firewall.Create((int)_port.Value);
			CheckFirewall();
		};
		_fwRemove.Click += delegate
		{
			_fwStatus.Text = "Waiting for the Windows admin prompt...";
			_fwStatus.ForeColor = Theme.Warn;
			Refresh();
			bool flag = Firewall.Remove();
			_removedOnce = true;
			CheckFirewall(flag ? null : "The rule wasn't removed (the admin prompt was declined?).");
		};
		panel5.Controls.Add(_fwStatus);
		panel5.Controls.Add(_fwAdd);
		panel5.Controls.Add(_fwRemove);
		panel.Controls.Add(hp);
		_joinPanel = Theme.CardPanel("Join a game", 28, 200, 712, 322);
		Button button2 = Theme.Btn("Paste invite link", 556, 10, 140, 28);
		Theme.Tip.SetToolTip(button2, "Fills in the host's address, port and game password from an invite link you copied.");
		button2.Click += delegate
		{
			string text = "";
			try
			{
				text = Clipboard.GetText();
			}
			catch
			{
			}
			Invite invite = Invite.Find(text);
			if (invite == null)
			{
				_lobbyHead.Text = "There's no TABMP invite link on the clipboard - copy the whole link the host sent you.";
				_lobbyHead.ForeColor = Theme.Warn;
			}
			else
			{
				ApplyInvite(invite);
			}
		};
		_joinPanel.Controls.Add(button2);
		Panel joinPanel = _joinPanel;
		joinPanel.Controls.Add(Theme.L("Host address", 16, 46, Theme.Small, Theme.Sub));
		_joinAddr = Theme.Combo(16, 64, 300, editable: true);
		foreach (string recentHost in _s.RecentHosts)
		{
			_joinAddr.Items.Add(recentHost);
		}
		_joinAddr.Text = _s.JoinAddress;
		_joinAddr.TextChanged += delegate
		{
			if (!_applyingInvite)
			{
				Invite inv = Invite.Find(_joinAddr.Text);
				if (inv != null)
				{
					BeginInvoke((Action)delegate
					{
						ApplyInvite(inv);
					});
				}
			}
		};
		Theme.Tip.SetToolTip(_joinAddr, "The host's address - or paste the host's invite link here.");
		joinPanel.Controls.Add(_joinAddr);
		joinPanel.Controls.Add(Theme.L("Port", 330, 46, Theme.Small, Theme.Sub));
		_joinPort = Theme.Num(_s.JoinPort, 1025, 65000, 330, 64, 100);
		joinPanel.Controls.Add(_joinPort);
		Button button3 = Theme.Btn("Check host", 446, 60, 130, 30);
		joinPanel.Controls.Add(Theme.L("Game password", 590, 46, Theme.Small, Theme.Sub, 106));
		_joinPw = Theme.Box(_s.JoinPassword, 590, 64, 106);
		_joinPw.MaxLength = 64;
		_joinPw.TextChanged += delegate
		{
			_s.JoinPassword = _joinPw.Text;
		};
		Theme.Tip.SetToolTip(_joinPw, "The host's game password, if it set one.");
		joinPanel.Controls.Add(_joinPw);
		Theme.Tip.SetToolTip(button3, "Asks the host's game who is connected (the lobby also refreshes every 3 seconds).");
		button3.Click += delegate
		{
			QueryLobby(userAsked: true);
		};
		joinPanel.Controls.Add(button3);
		joinPanel.Controls.Add(Theme.L("Lobby", 16, 104, Theme.Small, Theme.Sub));
		_lobbyHead = Theme.L("Type the host's address - the lobby shows once the host's game is running.", 16, 122, Theme.Body, Theme.Sub, 676);
		_lobbyRows = new Panel
		{
			Location = new Point(16, 166),
			Size = new Size(676, 144),
			BackColor = Theme.Card,
			AutoScroll = true
		};
		joinPanel.Controls.Add(_lobbyHead);
		joinPanel.Controls.Add(_lobbyRows);
		panel.Controls.Add(joinPanel);
		Panel panel6 = Theme.CardPanel("Display", 28, 534, 460, 96);
		panel6.Controls.Add(Theme.L("Window", 16, 46, Theme.Small, Theme.Sub));
		_window = Theme.Combo(16, 64, 250);
		_window.Items.AddRange(new object[4] { "The game's own setting", "Window 1280 x 720", "Window 1600 x 900", "Window 1920 x 1080" });
		_window.SelectedIndex = ((_s.Window == "1280x720") ? 1 : ((_s.Window == "1600x900") ? 2 : ((_s.Window == "1920x1080") ? 3 : 0)));
		panel6.Controls.Add(_window);
		panel6.Controls.Add(Theme.L("Monitor", 282, 46, Theme.Small, Theme.Sub));
		_monitor = Theme.Num(_s.Monitor, 0, 8, 282, 64, 70);
		panel6.Controls.Add(_monitor);
		panel6.Controls.Add(Theme.L("0 = the main monitor", 360, 62, Theme.Small, Theme.Sub, 90));
		panel.Controls.Add(panel6);
		_launch = Theme.Btn("HOST GAME", 500, 534, 240, 52, primary: true);
		_launch.Click += delegate
		{
			Launch();
		};
		panel.Controls.Add(_launch);
		Button button4 = Theme.Btn("Start game (in-game menu)", 500, 594, 240, 36);
		Theme.Tip.SetToolTip(button4, "Starts They Are Billions with the mod's Multiplayer menu (New Game > Multiplayer):\nhost a new or saved game, or join one, from inside the game. Single-player games stay the normal game.");
		button4.Click += delegate
		{
			LaunchMenu();
		};
		panel.Controls.Add(button4);
		_installLine = Theme.L(InstallSummary(out var ok), 30, 642, Theme.Small, ok ? Theme.Sub : Theme.Bad, 712);
		panel.Controls.Add(_installLine);
		return panel;
		Panel Sub(string title, int y, int h)
		{
			Panel panel7 = Theme.CardPanel(null, 372, y, 324, h);
			panel7.BackColor = Color.FromArgb(40, 42, 49);
			panel7.Controls.Add(Theme.L(title, 12, 8, Theme.Small, Theme.Sub));
			hp.Controls.Add(panel7);
			return panel7;
		}
	}

	/// <summary>Shows the host or join panel and sets the launch button's text.</summary>
	private void UpdateHostJoin()
	{
		_hostPanel.Visible = _s.Hosting;
		_joinPanel.Visible = !_s.Hosting;
		(Button, bool)[] array = new(Button, bool)[2]
		{
			(_bHost, _s.Hosting),
			(_bJoin, !_s.Hosting)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(Button, bool) tuple = array[i];
			Button item = tuple.Item1;
			bool item2 = tuple.Item2;
			item.BackColor = (item2 ? Theme.Accent : Theme.Field);
			item.ForeColor = (item2 ? Color.FromArgb(20, 20, 20) : Theme.Text);
			item.FlatAppearance.BorderColor = (item2 ? Theme.Accent : Theme.Border);
		}
		_launch.Text = (_s.Hosting ? "HOST GAME" : "JOIN GAME");
	}

	/// <summary>This PC's LAN IPv4 addresses (no loopback or link-local), 192.168.x first.</summary>
	private static IEnumerable<string> LanAddresses()
	{
		try
		{
			return (from a in (from n in NetworkInterface.GetAllNetworkInterfaces()
					where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
					select n).SelectMany((NetworkInterface n) => n.GetIPProperties().UnicastAddresses)
				where a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254")
				select a.Address.ToString() into a
				orderby (!a.StartsWith("192.168.")) ? (a.StartsWith("10.") ? 1 : 2) : 0
				select a).Distinct().ToList();
		}
		catch
		{
			return new string[0];
		}
	}

	/// <summary>Copies text to the clipboard and shows "Copied" on the button for a moment.</summary>
	private static void Copy(string text, Button b)
	{
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		try
		{
			Clipboard.SetText(text);
			b.Text = "Copied";
			Timer t = new Timer
			{
				Interval = 1500
			};
			t.Tick += delegate
			{
				b.Text = "Copy";
				t.Dispose();
			};
			t.Start();
		}
		catch
		{
		}
	}

	/// <summary>Finds this PC's public IPv4 address from the first "what is my IP" service that answers.</summary>
	private void FetchPublicIp()
	{
		Task.Run(delegate
		{
			string ip = null;
			try
			{
				ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
			}
			catch
			{
			}
			string[] array = new string[3] { "https://api.ipify.org", "https://icanhazip.com", "https://checkip.amazonaws.com" };
			foreach (string requestUriString in array)
			{
				try
				{
					HttpWebRequest obj2 = (HttpWebRequest)WebRequest.Create(requestUriString);
					obj2.Timeout = 4000;
					obj2.ReadWriteTimeout = 4000;
					obj2.UserAgent = "TABMP-launcher";
					using WebResponse webResponse = obj2.GetResponse();
					using StreamReader streamReader = new StreamReader(webResponse.GetResponseStream());
					string text = streamReader.ReadToEnd().Trim();
					if (IPAddress.TryParse(text, out var address) && address.AddressFamily == AddressFamily.InterNetwork)
					{
						ip = text;
						break;
					}
				}
				catch
				{
				}
			}
			try
			{
				BeginInvoke((Action)delegate
				{
					_publicIp = ip;
					_addrPublic.Text = ip ?? "couldn't find out (no internet connection?)";
					_addrPublic.ForeColor = ((ip != null) ? Theme.Text : Theme.Warn);
				});
			}
			catch
			{
			}
		});
	}

	/// <summary>Checks in the background whether the host port is open in the firewall, and shows it with the add / remove buttons.</summary>
	private void CheckFirewall(string note = null)
	{
		if (_fwStatus == null)
		{
			return;
		}
		int port = (int)_port.Value;
		Task.Run(delegate
		{
			string w1;
			List<string> rules;
			bool? a = Firewall.Check(port, _exe, out w1, out rules);
			bool? b = a;
			_ = w1;
			bool ours = Firewall.OurRuleExists();
			try
			{
				BeginInvoke((Action)delegate
				{
					bool flag = a == true && b == true;
					string text = ((!a.HasValue) ? ("Couldn't check the firewall: " + w1 + ".") : (flag ? $"Port {port} is open for incoming connections - {w1}." : $"Port {port} isn't open: {w1}."));
					if (flag && !ours && note == null && _removedOnce)
					{
						text = "This launcher's rule is removed, but the ports are still open - " + w1 + ". Remove that one in Windows Defender Firewall if you want them closed.";
					}
					SetFwStatus((note != null) ? (note + " " + text) : text, rules);
					_fwStatus.ForeColor = ((note != null) ? Theme.Warn : ((!a.HasValue) ? Theme.Warn : (flag ? Theme.Good : Theme.Bad)));
					_fwAdd.Visible = !flag;
					_fwRemove.Visible = ours;
					bool flag2 = _fwAdd.Visible && _fwRemove.Visible;
					Button fwAdd = _fwAdd;
					int height = (_fwRemove.Height = S(flag2 ? 24 : 28));
					fwAdd.Height = height;
					_fwAdd.Top = S(flag2 ? 20 : 30);
					_fwRemove.Top = (flag2 ? (_fwAdd.Bottom + S(2)) : _fwAdd.Top);
				});
			}
			catch
			{
			}
		});
	}

	/// <summary>Shows the firewall status (and the rules that allow the port).</summary>
	private void SetFwStatus(string text, List<string> rules)
	{
		TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
		Size box = new Size(_fwStatus.Width, int.MaxValue);
		string text2 = text;
		if (!Fits(text))
		{
			int num = 0;
			int num2 = text.Length;
			while (num < num2)
			{
				int num3 = (num + num2 + 1) / 2;
				if (Fits(text.Substring(0, num3).TrimEnd(' ', ',', '-') + "..."))
				{
					num = num3;
				}
				else
				{
					num2 = num3 - 1;
				}
			}
			text2 = text.Substring(0, num).TrimEnd(' ', ',', '-') + "...";
		}
		_fwStatus.Text = text2;
		string caption = ((rules != null && rules.Count > 1) ? (text.Split(new string[1] { " - allowed by " }, StringSplitOptions.None)[0].TrimEnd('.') + $".\n\nAllowed by {rules.Count} firewall rules:\n" + string.Join("\n", rules.Select((string r) => "  " + r))) : text);
		Theme.Tip.SetToolTip(_fwStatus, caption);
		bool Fits(string t)
		{
			return TextRenderer.MeasureText(t, _fwStatus.Font, box, flags).Height <= _fwStatus.Height;
		}
	}

	/// <summary>Asks the host's status server what it is doing (in the background); <paramref name="userAsked"/> shows progress and errors.</summary>
	private void QueryLobby(bool userAsked)
	{
		string host = _joinAddr.Text.Trim();
		int port = (int)_joinPort.Value;
		if (host == "" || _querying)
		{
			if (userAsked && host == "")
			{
				_lobbyHead.Text = "Type the host's address first.";
				_lobbyHead.ForeColor = Theme.Warn;
			}
			return;
		}
		_querying = true;
		if (userAsked)
		{
			_lobbyHead.Text = "Asking " + host + "...";
			_lobbyHead.ForeColor = Theme.Sub;
		}
		Task.Run(delegate
		{
			string err;
			string text = StatusServer.Query(host, port, 2500, out err);
			BeginInvoke((Action)delegate
			{
				_querying = false;
				ShowLobby(host, text, err);
			});
		});
	}

	/// <summary>Shows the host's status: its version (warning if it differs), state, map and players.</summary>
	private void ShowLobby(string host, string text, string err)
	{
		_lobbyRows.Controls.Clear();
		if (text == null || !text.StartsWith("TABMP-STATUS"))
		{
			_lobbyHead.Text = "Can't reach " + host + ": " + (err ?? "not a TABMP host") + ". The host's game must be running, and its firewall open.";
			_lobbyHead.ForeColor = Theme.Bad;
			return;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		List<string[]> list = new List<string[]>();
		string[] array = text.Split('\n');
		foreach (string text2 in array)
		{
			int num = text2.IndexOf('=');
			if (num > 0)
			{
				string text3 = text2.Substring(0, num);
				string text4 = text2.Substring(num + 1).Trim();
				if (text3 == "player")
				{
					list.Add(text4.Split('|'));
				}
				else
				{
					dictionary[text3] = text4;
				}
			}
		}
		string value;
		string text5 = (dictionary.TryGetValue("version", out value) ? value : "?");
		string value2;
		string text6 = (dictionary.TryGetValue("mode", out value2) ? value2 : "2");
		string value3;
		string text7 = (dictionary.TryGetValue("state", out value3) ? value3 : "?");
		// 0.14.7: a host still starting may not have said its version yet ("?"): not a mismatch.
		bool flag = text5 == (TABMP.ModInfo.Version) || text5 == "?";
		string text8 = GameMd5();
		string value4;
		bool flag2 = !dictionary.TryGetValue("game", out value4) || string.IsNullOrEmpty(value4) || value4 == "?" || text8 == null || value4 == text8;
		// 0.14.7: GOG with Steam is fine with cross-play (on by default since 0.14.6): shown as information, not a problem.
		string crossNote = "";
		if (!flag2 && _cfg.CrossPlay && ModInfo.BuildFor(value4) != null && ModInfo.BuildFor(text8) != null)
		{
			flag2 = true;
			crossNote = "  ·  cross-play (host: " + ModInfo.BuildFor(value4).Name + ", you: " + ModInfo.BuildFor(text8).Name + ")";
		}
		string text9 = (dictionary.ContainsKey("password") ? "\nThis game has a password." : "");
		if (dictionary.TryGetValue("map", out var value5))
		{
			string[] array2 = value5.Split('|');
			if (array2.Length >= 4)
			{
				text9 = text9 + "\nMap: " + array2[0] + "  ·  " + array2[1] + "  ·  " + array2[2] + "  ·  seed " + array2[3];
			}
		}
		_lobbyHead.Text = "Host reachable  ·  " + ((text6 == "2") ? "2-player game" : (text6 + "-player game")) + "  ·  " + text7 + "  ·  TABMP " + text5 + ((!flag) ? ("  -  YOU HAVE " + TABMP.ModInfo.Version + ": update first") : "") + crossNote + ((!flag2) ? ("  -  DIFFERENT GAME VERSION (host: " + (ModInfo.BuildFor(value4)?.Name ?? "unknown") + ", you: " + (ModInfo.BuildFor(text8)?.Name ?? "unknown") + ")") : "") + text9;
		_lobbyHead.ForeColor = ((flag && flag2) ? Theme.Good : Theme.Bad);
		int num2 = 4;
		foreach (string[] item in list)
		{
			int result;
			int num3 = (int.TryParse(item[0], out result) ? result : 0);
			Panel value6 = new Panel
			{
				Location = new Point(S(6), S(num2 + 5)),
				Size = new Size(S(12), S(12)),
				BackColor = Pings.Colors[num3 % 8]
			};
			_lobbyRows.Controls.Add(value6);
			_lobbyRows.Controls.Add(Theme.L((item.Length > 1) ? item[1] : "?", S(26), S(num2), Theme.Bold, Theme.Text, S(256)));
			_lobbyRows.Controls.Add(Theme.L(Pings.ColorNames[num3 % 8] + "  ·  " + ((item.Length > 3) ? item[3] : "") + "  ·  TABMP " + ((item.Length > 2) ? item[2] : "?"), S(290), S(num2 + 1), Theme.Small, Theme.Sub, S(370)));
			num2 += 26;
		}
	}

	/// <summary>The MD5 of the game exe.</summary>
	private string GameMd5()
	{
		return GameFolder.Md5(_gameDir);
	}

	/// <summary>Reads the controls into the settings and saves them.</summary>
	private void SaveSettings()
	{
		_s.Name = new string((from ch in _name.Text.Trim()
			where ch != '|' && ch != '=' && !char.IsControl(ch)
			select ch).ToArray());
		_s.Players = _players.SelectedIndex + 2;
		_s.Port = (int)_port.Value;
		_s.JoinPort = (int)_joinPort.Value;
		_s.Delay = ((_delay.SelectedIndex == 3) ? 9 : ((_delay.SelectedIndex == 2) ? 6 : ((_delay.SelectedIndex == 1) ? 3 : 0)));
		_s.QuickStart = _dCoopQuick.Checked;
		_s.QuickNoResearch = _dCoopQuickNoResearch.Checked;
		_s.AutoResync = true;   // 0.14.8: always on (the checkbox is gone)
		_s.JoinAddress = _joinAddr.Text.Trim();
		_s.Window = (new string[4] { "", "1280x720", "1600x900", "1920x1080" })[Math.Max(0, _window.SelectedIndex)];
		_s.Monitor = (int)_monitor.Value;
		_s.ShowMoveMarkers = _oMove.Checked;
		_s.ShowBuildMarkers = _oBuild.Checked;
		_s.ShowGhosts = _oGhosts.Checked;
		_s.ShowPings = _oPings.Checked;
		_s.PingSound = _oSound.Checked;
		_s.ShowInfo = _oInfo.Checked;
		_s.PingSeconds = (int)_oSecs.Value;
		_s.Threads = ThreadChoices[Math.Max(0, _oThreads.SelectedIndex)];
		_s.CoopDiagnostics = _dCoop.Checked;
		_s.EndTestKeys = _dEnd.Checked;
		_s.AutoClean = _dAuto.Checked;
		_s.BugPrivacy = _dPrivacy.Checked;
		_s.KeepRuns = (int)_dKeep.Value;
		try
		{
			_s.Save(_settingsPath);
		}
		catch
		{
		}
	}

	/// <summary>Puts the display options into a config.</summary>
	private void ApplyOptions(Config c)
	{
		ApplyOptions(c, _s);
	}

	/// <summary>Puts the settings every mode shares (name, display options, window, engine, threads) into a config.</summary>
	internal static void ApplyOptions(Config c, LauncherSettings _s)
	{
		c.PlayerName = _s.Name;
		c.ShowMoveMarkers = _s.ShowMoveMarkers;
		c.ShowBuildMarkers = _s.ShowBuildMarkers;
		c.ShowGhosts = _s.ShowGhosts;
		c.ShowPings = _s.ShowPings;
		c.PingSound = _s.PingSound;
		c.PingSeconds = _s.PingSeconds;
		c.ShowInfo = _s.ShowInfo;
		c.OrderMarkers = true;
		c.Window = _s.Window;
		c.Monitor = _s.Monitor;
		c.WindowPos = "";
		c.Engine = _s.Engine;
		c.Instance = "";
		c.Parallel = _s.Threads;
		c.Smooth = true;
	}

	/// <summary>The launch button: checks the name, game folder and choices, then closes with the host or join config.</summary>
	private void Launch()
	{
		SaveSettings();
		if (string.IsNullOrWhiteSpace(_s.Name))
		{
			_name.Focus();
			_name.BackColor = Color.FromArgb(80, 40, 40);
			return;
		}
		if (!GameFolder.IsSupported(_gameDir))
		{
			MessageBox.Show(this, GameFolder.Describe(_gameDir, out var _) + "\n\nPick the game folder on the About / install page.", "TABMP - game folder", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			Show("about");
			return;
		}
		Config cfg = _cfg;
		ApplyPlay(cfg, _s);
		if (_s.Hosting && _s.HostGame == "load" && string.IsNullOrEmpty(_s.HostSave))
		{
			Show("game");
			MessageBox.Show(this, "Pick the save to load first (Game setup).", "TABMP");
			return;
		}
		if (!_s.Hosting)
		{
			if (string.IsNullOrWhiteSpace(_s.JoinAddress))
			{
				_joinAddr.Focus();
				return;
			}
			_s.AddRecent(_s.JoinAddress);
			try
			{
				_s.Save(_settingsPath);
			}
			catch
			{
			}
		}
		Result = cfg;
		base.DialogResult = DialogResult.OK;
		Close();
	}

	/// <summary>Starts the game in the menu mode (host or join from the game's own menu).</summary>
	private void LaunchMenu()
	{
		SaveSettings();
		if (string.IsNullOrWhiteSpace(_s.Name))
		{
			_name.Focus();
			_name.BackColor = Color.FromArgb(80, 40, 40);
			return;
		}
		if (!GameFolder.IsSupported(_gameDir))
		{
			MessageBox.Show(this, GameFolder.Describe(_gameDir, out var _) + "\n\nPick the game folder on the About / install page.", "TABMP - game folder", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			Show("about");
			return;
		}
		Config cfg = _cfg;
		ApplyMenu(cfg, _s);
		Result = cfg;
		base.DialogResult = DialogResult.OK;
		Close();
	}

	/// <summary>
	/// The menu mode's config: both the host and the join config are prepared (base64 in MenuHost / MenuJoin), so the
	/// in-game menu can start either without the launcher.
	/// </summary>
	internal static void ApplyMenu(Config c, LauncherSettings s)
	{
		bool hosting = s.Hosting;
		try
		{
			c.MenuHost = Role(host: true);
			c.MenuJoin = Role(host: false);
		}
		finally
		{
			s.Hosting = hosting;
		}
		ApplyOptions(c, s);
		c.Mode = Mode.Menu;
		string Role(bool host)
		{
			Config config = Config.Deserialize(c.Serialize());
			s.Hosting = host;
			ApplyPlay(config, s);
			if (host)
			{
				config.HostGame = "";
				config.HostSave = "";
			}
			return Convert.ToBase64String(Encoding.UTF8.GetBytes(config.Serialize()));
		}
	}

	/// <summary>The host or join config from the settings (the host runs the multi-core simulation; the client follows the host's).</summary>
	internal static void ApplyPlay(Config c, LauncherSettings _s)
	{
		ApplyOptions(c, _s);
		c.Mode = (_s.Hosting ? Mode.Host : Mode.Join);
		c.Port = (_s.Hosting ? _s.Port : _s.JoinPort);
		c.Players = _s.Players;
		c.InputDelay = ((_s.Delay > 0) ? _s.Delay : 3);
		c.AutoDelay = _s.Delay <= 0;
		c.QuickStart = _s.Hosting && (_s.QuickStart || _s.QuickNoResearch);
		c.QuickTechs = !_s.QuickNoResearch;
		c.MultiCore = _s.Hosting;
		// 0.14.8: c.AutoResync is left as it is - on, unless --no-auto-resync (testing) turned it off; the checkbox is gone.
		c.JoinAddress = _s.JoinAddress;
		c.HostGame = (_s.Hosting ? _s.HostGame : "");
		c.Password = (_s.Hosting ? _s.HostPassword : _s.JoinPassword);
		c.Upnp = _s.Hosting && _s.Upnp;
		c.NewGameName = _s.NewName;
		c.NewTheme = _s.NewTheme;
		c.NewSeed = (_s.SeedRandom ? "" : _s.NewSeed);
		c.HostSave = _s.HostSave;
		c.NewDuration = SeedBook.Durations[_s.NewDur];
		c.NewPopulation = SeedBook.Populations[_s.NewPop];
		c.MapScale = _s.MapScale;
		c.ZombieSpread = _s.ZombieSpread;
		c.ZombieTypes = _s.ZombieTypes;
		c.ZombieExtras = _s.ZombieExtras;
		// mc38: multi-colony (only a new map the host makes; the joining player gets the host's map)
		c.Colonies = ((_s.Hosting && _s.HostGame == "new" && _s.MultiColony) ? 2 : 1);
		c.EvenStarts = _s.EvenStarts;
		c.BandDensity = _s.BandDensity;
		c.ColonyExtras = _s.ColonyExtras;
		c.Diagnostics = _s.CoopDiagnostics;
		c.DrawTrace = _s.CoopDiagnostics;
		c.Verbose = false;
		c.Watch = false;
		c.Profile = false;
		c.EndTest = _s.EndTestKeys;
	}

	/// <summary>Builds the Options page.</summary>
	private Panel BuildOptions()
	{
		Panel panel = Page("Game options", "Every player sets their own.");
		Panel panel2 = Theme.CardPanel("Indicators", 28, 92, 712, 292);
		_oMove = Theme.Check("Show the other players' move and attack orders (a marker in their colour)", _s.ShowMoveMarkers, 16, 48);
		_oBuild = Theme.Check("Show where the other players place buildings (a marker around the site)", _s.ShowBuildMarkers, 16, 78);
		_oGhosts = Theme.Check("Show the other players' building ghosts while they place buildings", _s.ShowGhosts, 16, 108);
		Theme.Tip.SetToolTip(_oGhosts, "While another player has a building on their cursor, you see the game's green placement cells where\nthey're about to put it (red where a cell is blocked), the same as your own.");
		_oPings = Theme.Check("Show pings (yours and the other players')", _s.ShowPings, 16, 148);
		_oSound = Theme.Check("Ping sound", _s.PingSound, 36, 178);
		panel2.Controls.Add(Theme.L("Ping duration", 36, 214, Theme.Body, Theme.Sub));
		_oSecs = Theme.Num(_s.PingSeconds, 1, 30, 150, 211, 70);
		panel2.Controls.Add(Theme.L("seconds", 228, 214, Theme.Body, Theme.Sub));
		_oPings.CheckedChanged += delegate
		{
			DarkCheck oSound2 = _oSound;
			bool enabled2 = (_oSecs.Enabled = _oPings.Checked);
			oSound2.Enabled = enabled2;
		};
		DarkCheck oSound = _oSound;
		bool enabled = (_oSecs.Enabled = _oPings.Checked);
		oSound.Enabled = enabled;
		_oInfo = Theme.Check("Show the TABMP info text when the game starts (top left: tick, connection, sync)", _s.ShowInfo, 16, 252);
		Theme.Tip.SetToolTip(_oInfo, "The small status text in the top left corner of the game. Ctrl + Shift + I shows or hides it during the game.");
		Control[] array = new Control[7] { _oMove, _oBuild, _oGhosts, _oPings, _oSound, _oSecs, _oInfo };
		foreach (Control value in array)
		{
			panel2.Controls.Add(value);
		}
		panel.Controls.Add(panel2);
		Panel panel3 = Theme.CardPanel("Performance", 28, 396, 712, 88);
		panel3.Controls.Add(Theme.L("Threads on this PC", 16, 50, Theme.Body, Theme.Sub));
		_oThreads = Theme.Combo(170, 47, 150);
		int[] threadChoices = ThreadChoices;
		for (int i = 0; i < threadChoices.Length; i++)
		{
			int num = threadChoices[i];
			_oThreads.Items.Add((num == 0) ? $"Auto ({Config.AutoThreads})" : num.ToString());
		}
		_oThreads.SelectedIndex = Math.Max(0, Array.IndexOf(ThreadChoices, _s.Threads));
		Theme.Tip.SetToolTip(_oThreads, $"How many worker threads this PC uses for the multi-core simulation ({Environment.ProcessorCount} cores here).\nThe game is the same with any number; more than 4 rarely helps and leaves fewer cores for drawing.");
		panel3.Controls.Add(_oThreads);
		panel3.Controls.Add(Theme.L("(the multi-core simulation's worker threads; Auto suits most PCs)", 332, 52, Theme.Small, Theme.Sub, 360));
		panel.Controls.Add(panel3);
		Panel panel4 = Theme.CardPanel("Controls (co-op)", 28, 496, 712, 288);
		int num2 = 46;
		(string, string)[] array2 = new(string, string)[8]
		{
			("Shift + middle mouse button", "Ping the map (or the minimap) for everyone."),
			("Ctrl + Shift + P", "Look at the latest ping (again: the one before)."),
			("Hold ` (left of 1)", "Show the player list: colours, connection, sync."),
			("Space", "Pause or unpause the game for everyone."),
			("Ctrl + Shift + R", "Resync: the host's game is sent to everyone again."),
			("Ctrl + Shift + Enter", "Host, 3+ players: start with the players connected so far."),
			("Ctrl + Shift + I", "Show or hide the TABMP info text (top left)."),
			("Mayor window", "Every player votes; the most votes wins, and a tie is a coin flip.")
		};
		for (int i = 0; i < array2.Length; i++)
		{
			var (t, t2) = array2[i];
			panel4.Controls.Add(Theme.L(t, 16, num2, Theme.Bold, Theme.Accent, 216));
			panel4.Controls.Add(Theme.L(t2, 240, num2, Theme.Body, Theme.Text, 456));
			num2 += 29;
		}
		panel.Controls.Add(panel4);
		return panel;
	}

	/// <summary>Builds the Diagnostics page.</summary>
	private Panel BuildDiagnostics()
	{
		Panel panel = Page("Diagnostics", null);
		ToolTip tip = Theme.Tip;
		Panel panel2 = Theme.CardPanel("Record and replay", 28, 92, 712, 190);
		Button button = Theme.Btn("Record a solo game", 16, 46, 170);
		tip.SetToolTip(button, "Starts a single-player game that records every command, so it can be replayed and checked for desyncs later.");
		_dDump = Theme.Check("Detailed field dump (slower)", v: false, 200, 52, 220);
		tip.SetToolTip(_dDump, "Also writes the whole game state often - finds the exact difference, but the game runs slower.");
		button.Click += delegate
		{
			LaunchRecord();
		};
		panel2.Controls.Add(button);
		panel2.Controls.Add(_dDump);
		panel2.Controls.Add(Theme.L("Recording", 16, 96, Theme.Small, Theme.Sub));
		_dRec = Theme.Combo(16, 114, 300);
		tip.SetToolTip(_dRec, "Which recording the buttons on the right use.");
		panel2.Controls.Add(_dRec);
		Button button2 = Theme.Btn("Replay and compare", 330, 110, 180);
		Button button3 = Theme.Btn("Profile (2 replays)", 516, 110, 180);
		Button button4 = Theme.Btn("Find the first difference", 330, 146, 366);
		tip.SetToolTip(button2, "Replays the recording without you playing and checks that it comes out exactly the same (no desync).");
		tip.SetToolTip(button3, "Replays the recording twice (fast paths on and off) and writes how long each part of the game takes.");
		tip.SetToolTip(button4, "If a replay differs, replays again with more and more detail to find the first tick and value that differ.");
		button2.Click += delegate
		{
			RunTool("Replay and compare", new string[2]
			{
				"--replay " + RecArg() + " --unattended --auto --draw-trace --instance diag",
				"--compare-all " + RecArg()
			}, "TABMP_compare.txt");
		};
		button3.Click += delegate
		{
			RunTool("Profile", new string[3]
			{
				"--replay " + RecArg() + " --unattended --auto --profile --draw-trace --instance prof",
				"--replay " + RecArg() + " --unattended --auto --profile --no-fast-paths --draw-trace --instance profold",
				"--compare-all " + RecArg()
			}, "TABMP_compare.txt");
		};
		button4.Click += delegate
		{
			RunTool("Hunt", new string[1] { "--hunt " + RecArg() }, "TABMP_hunt.txt");
		};
		panel2.Controls.Add(button2);
		panel2.Controls.Add(button3);
		panel2.Controls.Add(button4);
		panel.Controls.Add(panel2);
		Panel panel3 = Theme.CardPanel("Co-op diagnostics", 28, 294, 712, 136);
		_dCoop = Theme.Check("Full diagnostic logging in co-op games (slower - turn on to reproduce a bug)", _s.CoopDiagnostics, 16, 46);
		_dCoopQuick = Theme.Check("Quick start", _s.QuickStart && !_s.QuickNoResearch, 16, 74);
		_dCoopQuickNoResearch = Theme.Check("Quick start without research", _s.QuickNoResearch, 200, 74);
		// one or the other
		_dCoopQuick.CheckedChanged += delegate
		{
			if (_dCoopQuick.Checked)
			{
				_dCoopQuickNoResearch.Checked = false;
			}
		};
		_dCoopQuickNoResearch.CheckedChanged += delegate
		{
			if (_dCoopQuickNoResearch.Checked)
			{
				_dCoopQuick.Checked = false;
			}
		};
		tip.SetToolTip(_dCoopQuickNoResearch, "For testing research: like the quick start (20000 gold, 999 of everything else, building and research 5x faster,\nearly waves), but no technologies are researched.");
		_dEnd = Theme.Check("Test keys: Ctrl+Shift+F11 win, F12 lose, D / G / O force a desync", _s.EndTestKeys, 16, 102);
		tip.SetToolTip(_dCoop, "Writes detailed logs in co-op games (what each player ran, every tick). Makes bug reports far more useful.");
		tip.SetToolTip(_dCoopQuick, "For testing: co-op games you host and solo recordings start with 20000 gold,\nall technologies, 999 of everything else and early waves.");
		tip.SetToolTip(_dEnd, "For testing, during a co-op game:\nCtrl+Shift+F11 / F12 end the game at once (the win and loss screens).\nCtrl+Shift+D moves a zombie, Ctrl+Shift+G adds 10 wood, Ctrl+Shift+O gives one of your units\na move order - each on this PC only:\nthe two games go out of step, to test the desync report and the resync.\nWorks on the host's and the joining player's PC.\nAlso runs the map test at every new game you host or record (map-test.txt in its recording folder).");
		panel3.Controls.Add(_dCoop);
		panel3.Controls.Add(_dCoopQuick);
		panel3.Controls.Add(_dCoopQuickNoResearch);
		panel3.Controls.Add(_dEnd);
		panel.Controls.Add(panel3);
		// 0.14.8: the card is laid out in three rows with dividers - the report, where to send it, the recordings -
		// and its text is all in the body font (only the GitHub link stands out).
		Panel panel4 = Theme.CardPanel("Bug report", 28, 442, 712, 340);
		// 0.20.0: the logs of one game (every player's: each game sends its logs to the others), or the latest logs
		panel4.Controls.Add(Theme.L("Logs to send", 16, 50, Theme.Body, Theme.Sub));
		_dLogSet = Theme.Combo(130, 46, 566);
		tip.SetToolTip(_dLogSet, "Each co-op game keeps its logs in a folder of its own (logs\\<map>_<date>), with every player's logs\nin it: the players' games send their logs to each other while they play. Pick the game the bug happened in.\nThe newest 10 games are kept. \"The latest logs\" is the logs folder itself (this PC's latest logs only).");
		_dLogSet.DropDown += delegate
		{
			RefreshLogSets();
		};
		_dLogSet.SelectionChangeCommitted += delegate
		{
			_logSetPicked = true;
		};
		panel4.Controls.Add(_dLogSet);
		RefreshLogSets();
		Button button5 = Theme.Btn("Create bug report", 16, 86, 170, 32);
		tip.SetToolTip(button5, "Zips the chosen logs (and the recordings' text files) into one file on your desktop.");
		button5.Click += delegate
		{
			BugReport();
		};
		Button button8 = Theme.Btn("Open logs folder", 196, 86, 150, 32);
		tip.SetToolTip(button8, "Opens the logs folder: every log and report the launcher and the game write.");
		button8.Click += delegate
		{
			try
			{
				Process.Start("explorer.exe", "\"" + LogDir.Of(_modDir) + "\"");
			}
			catch
			{
			}
		};
		_dPrivacy = Theme.Check("Anonymize logs", _s.BugPrivacy, 366, 92, 150);
		tip.SetToolTip(_dPrivacy, "On: in the logs and text files copied into the zip, your Windows user name, your PC's name and your\nuser folder's path (C:\\Users\\...) become <user> / <pc>, and internet (public) IP addresses become x.x.x.x.\nLAN addresses (192.168..., 10...) and your player name are kept - they help find connection problems.\nRecordings and saves are copied unchanged. The files on your PC aren't changed.\nThe other players' logs were anonymized by their games before they were sent.\nOff: the report has the logs exactly as written.");
		_dWithRuns = Theme.Check("Include recordings (large)", v: false, 516, 92, 190);
		tip.SetToolTip(_dWithRuns, "Only when asked: adds the game's recordings (replays, saves) to the zip. They are usually too large for GitHub,\nso upload the zip where you were told to. Turns itself off again after the report is made.");
		panel4.Controls.Add(button5);
		panel4.Controls.Add(button8);
		panel4.Controls.Add(_dPrivacy);
		panel4.Controls.Add(_dWithRuns);
		panel4.Controls.Add(Theme.L("The bug report is a zip on your desktop with the chosen game's logs - yours and the other players'.", 16, 128, Theme.Body, Theme.Sub, 680));
		panel4.Controls.Add(Divider(158));
		panel4.Controls.Add(Theme.L("To report a bug, open an issue on GitHub (Issues > New issue), say what happened and what you were doing, and attach the zip:", 16, 168, Theme.Body, Theme.Sub, 680));
		LinkLabel linkLabel = new LinkLabel
		{
			Text = "https://github.com/Tanaille/TABMultiplayer",
			Location = new Point(16, 210),
			AutoSize = true,
			Font = Theme.Bold,
			BackColor = Color.Transparent,
			LinkColor = Theme.Accent,
			ActiveLinkColor = Color.FromArgb(245, 180, 80),
			VisitedLinkColor = Theme.Accent,
			LinkBehavior = LinkBehavior.HoverUnderline
		};
		linkLabel.LinkClicked += delegate
		{
			try
			{
				Process.Start("https://github.com/Tanaille/TABMultiplayer/issues");
			}
			catch
			{
			}
		};
		tip.SetToolTip(linkLabel, "Opens the project's GitHub issues page in your browser.");
		panel4.Controls.Add(linkLabel);
		panel4.Controls.Add(Divider(242));
		_dRuns = Theme.L("Runs folder: ...", 16, 258, Theme.Body, Theme.Sub, 270);
		panel4.Controls.Add(_dRuns);
		panel4.Controls.Add(Theme.L("Keep the newest", 296, 258, Theme.Body, Theme.Sub));
		_dKeep = Theme.Num(_s.KeepRuns, 1, 500, 404, 255, 60);
		tip.SetToolTip(_dKeep, "How many recordings \"Delete older\" and the automatic clean-up keep.");
		Button button6 = Theme.Btn("Delete older", 474, 252, 106, 30);
		tip.SetToolTip(button6, "Deletes every recording in the runs folder except the newest ones.");
		button6.Click += delegate
		{
			int num = (int)_dKeep.Value;
			if (MessageBox.Show($"Delete every recording except the newest {num}?", "TABMP", MessageBoxButtons.OKCancel) == DialogResult.OK)
			{
				CleanRuns(num);
				RefreshRuns();
			}
		};
		Button button7 = Theme.Btn("Open folder", 590, 252, 106, 30);
		tip.SetToolTip(button7, "Opens the mod's folder (settings, the logs folder and the runs folder) in Explorer.");
		button7.Click += delegate
		{
			try
			{
				Process.Start("explorer.exe", "\"" + _modDir + "\"");
			}
			catch
			{
			}
		};
		Control[] array = new Control[3] { _dKeep, button6, button7 };
		foreach (Control value in array)
		{
			panel4.Controls.Add(value);
		}
		panel.Controls.Add(panel4);
		_dAuto = Theme.Check("Delete older recordings automatically when the launcher starts", _s.AutoClean, 16, 298);
		tip.SetToolTip(_dAuto, "Keeps the runs folder small: on every launcher start, only the newest recordings are kept.\nRecordings of games that had a desync are always kept (the newest 10 of them): they're what's needed to find the desync's cause.");
		panel4.Controls.Add(_dAuto);
		_dOut = Theme.L("", 30, 796, Theme.Body, Theme.Sub, 712);
		panel.Controls.Add(_dOut);
		panel.Controls.Add(new Panel
		{
			Location = new Point(28, 838),
			Size = new Size(1, 1),
			BackColor = Theme.Bg
		});
		_dLog = new TextBox
		{
			Multiline = true,
			ReadOnly = true,
			Visible = false
		};
		return panel;
	}

	/// <summary>A thin horizontal line across a card, at height <paramref name="y"/>.</summary>
	private static Panel Divider(int y)
	{
		return new Panel
		{
			Location = new Point(16, y),
			Size = new Size(680, 1),
			BackColor = Theme.Border
		};
	}

	/// <summary>0.14.8: moves a page's controls below the title up by <paramref name="dy"/> (for pages without a subtitle).</summary>
	private static void ShiftUp(Panel page, int dy)
	{
		foreach (Control c in page.Controls)
		{
			if (c.Top >= 80)
			{
				c.Top -= dy;
			}
		}
	}

	/// <summary>The recording picked for the test tools: a quoted path, or "latest".</summary>
	private string RecArg()
	{
		if (_dRec.SelectedIndex > 0)
		{
			return "\"" + Path.Combine(_modDir, "runs", _dRec.SelectedItem.ToString()) + "\"";
		}
		return "latest";
	}

	/// <summary>Lists the recordings and measures the runs folder (in the background).</summary>
	private void RefreshRuns()
	{
		string runs = Path.Combine(_modDir, "runs");
		_dRec.Items.Clear();
		_dRec.Items.Add("The latest recording");
		if (Directory.Exists(runs))
		{
			foreach (DirectoryInfo item in (from d in new DirectoryInfo(runs).GetDirectories("rec-*")
				orderby d.Name descending
				select d).Take(40))
			{
				_dRec.Items.Add(item.Name);
			}
		}
		_dRec.SelectedIndex = 0;
		_dRuns.Text = "Runs folder: measuring...";
		Task.Run(delegate
		{
			long bytes = 0L;
			int i = 0;
			try
			{
				if (Directory.Exists(runs))
				{
					DirectoryInfo directoryInfo = new DirectoryInfo(runs);
					i = directoryInfo.GetDirectories().Length;
					bytes = directoryInfo.GetFiles("*", SearchOption.AllDirectories).Sum((FileInfo f) => f.Length);
				}
			}
			catch
			{
			}
			BeginInvoke((Action)delegate
			{
				_dRuns.Text = $"Runs folder: {i} recordings, {(double)bytes / 1073741824.0:0.00} GB";
			});
		});
	}

	/// <summary>Starts a recorded solo game.</summary>
	private void LaunchRecord()
	{
		SaveSettings();
		Config cfg = _cfg;
		ApplyOptions(cfg);
		cfg.Mode = Mode.Record;
		cfg.QuickStart = _dCoopQuick.Checked || _dCoopQuickNoResearch.Checked;
		cfg.QuickTechs = !_dCoopQuickNoResearch.Checked;
		cfg.MultiCore = true;
		cfg.FieldsPlayer = _dDump.Checked;
		cfg.Verbose = _dDump.Checked;
		cfg.EndTest = _s.EndTestKeys;
		Result = cfg;
		base.DialogResult = DialogResult.OK;
		Close();
	}

	/// <summary>Runs a test tool (this exe with tool arguments, one step after another) in the background and shows the first lines of its result.</summary>
	private void RunTool(string what, string[] steps, string resultFile)
	{
		SaveSettings();
		_dOut.ForeColor = Theme.Warn;
		_dOut.Text = what + ": running - leave the game windows alone until it's done...";
		Task.Run(delegate
		{
			string[] array = steps;
			foreach (string arguments in array)
			{
				try
				{
					using Process process = Process.Start(new ProcessStartInfo(_exe, arguments)
					{
						UseShellExecute = false,
						WorkingDirectory = _modDir
					});
					process.WaitForExit();
				}
				catch (Exception ex)
				{
					Exception ex2 = ex;
					Exception e = ex2;
					BeginInvoke((Action)delegate
					{
						_dOut.Text = what + " failed: " + e.Message;
						_dOut.ForeColor = Theme.Bad;
					});
					return;
				}
			}
			string path = LogDir.File(_modDir, resultFile);
			string first = (File.Exists(path) ? string.Join("  ", File.ReadLines(path).Take(6)) : "(no result file)");
			BeginInvoke((Action)delegate
			{
				_dOut.Text = what + " done: " + first;
				_dOut.ForeColor = ((first.Contains("DIVERG") || first.Contains("DIFFER")) ? Theme.Bad : Theme.Good);
			});
		});
	}

	/// <summary>Deletes old run folders: keeps the newest <paramref name="keep"/>, plus up to 10 that had a desync (for bug reports).</summary>
	private void CleanRuns(int keep)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(_modDir, "runs"));
		if (!directoryInfo.Exists)
		{
			return;
		}
		List<DirectoryInfo> source = (from d in directoryInfo.GetDirectories()
			where d.Name.StartsWith("rec-") || d.Name.StartsWith("coop-rec-")
			orderby d.LastWriteTimeUtc descending
			select d).ToList();
		List<DirectoryInfo> desynced = source.Where(HadDesync).ToList();
		foreach (DirectoryInfo item in source.Where((DirectoryInfo d) => !desynced.Contains(d)).ToList().Skip(keep)
			.Concat(desynced.Skip(10)))
		{
			try
			{
				item.Delete(recursive: true);
			}
			catch
			{
			}
		}
	}

	/// <summary>True if a run's coop.txt mentions a desync.</summary>
	private static bool HadDesync(DirectoryInfo d)
	{
		try
		{
			FileInfo[] files = d.GetFiles("coop.txt", SearchOption.AllDirectories);
			for (int i = 0; i < files.Length; i++)
			{
				if (File.ReadAllText(files[i].FullName).IndexOf("DESYNC", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	/// <summary>A choice in the bug report's list: a game's log folder, or (Dir null) the latest logs.</summary>
	private sealed class LogSet
	{
		public string Dir;

		public string Map;

		public string Text;

		public override string ToString()
		{
			return Text;
		}
	}

	/// <summary>
	/// 0.20.0: fills the bug report's list: the game log folders (logs\&lt;map&gt;_&lt;date&gt;, newest first, with the
	/// players whose logs are in them; "you" is the folder this PC wrote) and "The latest logs". Keeps the choice.
	/// </summary>
	private void RefreshLogSets()
	{
		if (_dLogSet == null)
		{
			return;
		}
		// until the player picks one, the newest game is chosen (games end while the launcher is open)
		string text = (_logSetPicked ? (_dLogSet.SelectedItem as LogSet)?.Dir : null);
		List<LogSet> list = new List<LogSet>();
		try
		{
			foreach (DirectoryInfo item in from d in new DirectoryInfo(LogDir.Of(_modDir)).GetDirectories()
				where File.Exists(Path.Combine(d.FullName, "game.txt"))
				orderby d.CreationTimeUtc descending
				select d)
			{
				Dictionary<string, string> dictionary = ReadKeys(Path.Combine(item.FullName, "game.txt"));
				dictionary.TryGetValue("map", out var value);
				dictionary.TryGetValue("started", out var value2);
				List<string> list2 = new List<string>();
				foreach (DirectoryInfo item2 in from d in item.GetDirectories()
					orderby (d.Name == "host") ? "0" : d.Name
					select d)
				{
					if (item2.Name == "host" || item2.Name.StartsWith("client"))
					{
						Dictionary<string, string> dictionary2 = ReadKeys(Path.Combine(item2.FullName, "owner.txt"));
						bool flag = dictionary2.TryGetValue("machine", out var value3) && string.Equals(value3, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
						list2.Add(item2.Name + (flag ? " (you)" : ""));
					}
				}
				DateTime result;
				string text2 = (DateTime.TryParse(value2, out result) ? result.ToString("d MMM HH:mm") : item.CreationTime.ToString("d MMM HH:mm"));
				list.Add(new LogSet
				{
					Dir = item.FullName,
					Map = (string.IsNullOrEmpty(value) ? item.Name : value),
					Text = $"{(string.IsNullOrEmpty(value) ? item.Name : value)} - {text2} - logs of {((list2.Count > 0) ? string.Join(", ", list2) : "no one yet")}"
				});
			}
		}
		catch
		{
		}
		list.Add(new LogSet
		{
			Text = "The latest logs"
		});
		_dLogSet.BeginUpdate();
		_dLogSet.Items.Clear();
		foreach (LogSet item3 in list)
		{
			_dLogSet.Items.Add(item3);
		}
		int num = list.FindIndex((LogSet x) => x.Dir == text);
		_dLogSet.SelectedIndex = ((num >= 0 && text != null) ? num : 0);
		_dLogSet.EndUpdate();
	}

	/// <summary>The key=value lines of a small text file (an empty table if it can't be read).</summary>
	private static Dictionary<string, string> ReadKeys(string path)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			if (File.Exists(path))
			{
				foreach (string item in File.ReadLines(path))
				{
					int num = item.IndexOf('=');
					if (num > 0)
					{
						dictionary[item.Substring(0, num).Trim()] = item.Substring(num + 1).Trim();
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	/// <summary>
	/// Makes a bug report zip on the desktop, anonymized if chosen (the files on the PC are not changed):
	/// <list type="bullet">
	/// <item>a game's log folder (0.20.0, the default): every player's logs, ZXLogs and recordings' text files in it;</item>
	/// <item>or the latest logs: this PC's logs folder and the text files of the 3 newest recordings;</item>
	/// </list>
	/// plus the settings and an about.txt (versions, install state, folders). With "Include recordings" the recordings
	/// themselves (the game's, or the 3 newest) go in too, and the box turns itself off again.
	/// </summary>
	private void BugReport()
	{
		SaveSettings();
		RefreshLogSets();
		LogSet set = (_dLogSet?.SelectedItem as LogSet) ?? new LogSet
		{
			Text = "latest"
		};
		bool withRuns = _dWithRuns != null && _dWithRuns.Checked;
		_dOut.ForeColor = Theme.Warn;
		_dOut.Text = "Creating the bug report...";
		Task.Run(delegate
		{
			try
			{
				string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
				string text = LastRole();
				_scrub = _s.BugPrivacy;
				string text4 = ((set.Dir == null) ? text : Regex.Replace(set.Map ?? "game", "[^A-Za-z0-9 _()+-]", ""));
				string text2 = Path.Combine(folderPath, $"TABMP bug report {text4} {DateTime.Now:yyyy-MM-dd HHmm}.zip");
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
				int num = 0;
				using (ZipArchive zipArchive = ZipFile.Open(text2, ZipArchiveMode.Create))
				{
					DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(_modDir, "runs"));
					List<DirectoryInfo> list = new List<DirectoryInfo>();
					if (set.Dir != null)
					{
						// the game's folder: every player's logs and the recordings' text files
						string fileName = Path.GetFileName(set.Dir);
						foreach (string item in Directory.GetFiles(set.Dir, "*", SearchOption.AllDirectories))
						{
							Add(zipArchive, item, "logs/" + fileName + "/" + item.Substring(set.Dir.Length + 1).Replace('\\', '/'));
						}
						string path3 = LogDir.File(_modDir, "TABMP_launcher.log");
						if (File.Exists(path3))
						{
							Add(zipArchive, path3, "logs/TABMP_launcher.log");
						}
						// this PC's recordings of the game (named in the role folders' runs\)
						if (directoryInfo.Exists)
						{
							HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
							foreach (string item2 in Directory.GetDirectories(set.Dir))
							{
								string path4 = Path.Combine(item2, "runs");
								if (Directory.Exists(path4))
								{
									foreach (string item3 in Directory.GetDirectories(path4))
									{
										hashSet.Add(Path.GetFileName(item3));
									}
								}
							}
							list = (from d in directoryInfo.GetDirectories()
								where hashSet.Contains(d.Name)
								select d).ToList();
						}
					}
					else
					{
						string[] array = new string[3] { "TABMP_*.log", "TABMP_*.txt", "ZXLog_*.txt" };
						foreach (string searchPattern in array)
						{
							string[] files = Directory.GetFiles(LogDir.Of(_modDir), searchPattern);
							foreach (string path in files)
							{
								Add(zipArchive, path, "logs/" + Path.GetFileName(path));
							}
						}
						if (directoryInfo.Exists)
						{
							list = (from d in directoryInfo.GetDirectories()
								where d.Name.StartsWith("rec-") || d.Name.StartsWith("coop-rec-")
								orderby d.LastWriteTimeUtc descending
								select d).Take(3).ToList();
						}
					}
					// the recordings: their text files always (desync reports, coop.txt...); the rest only when asked
					foreach (DirectoryInfo item4 in list)
					{
						FileInfo[] files2 = item4.GetFiles("*", SearchOption.AllDirectories);
						foreach (FileInfo fileInfo in files2)
						{
							// a game's folder already has its recordings' text files (every player's)
							if (withRuns || (set.Dir == null && TextTypes.Contains(fileInfo.Extension.ToLowerInvariant())))
							{
								Add(zipArchive, fileInfo.FullName, "runs/" + fileInfo.FullName.Substring(directoryInfo.FullName.Length + 1).Replace('\\', '/'));
								num++;
							}
						}
					}
					string[] array2 = new string[2] { "TABMP*.ini", "TABMP_gamedir.txt" };
					foreach (string searchPattern2 in array2)
					{
						string[] files = Directory.GetFiles(_modDir, searchPattern2);
						foreach (string path2 in files)
						{
							Add(zipArchive, path2, Path.GetFileName(path2));
						}
					}
					using StreamWriter streamWriter = new StreamWriter(zipArchive.CreateEntry("about.txt").Open());
					bool ok;
					string text3 = string.Format("TABMP {0}, protocol {1}\r\nLast game: {2}, player {3}\r\nLogs: {9}\r\nRecordings: {10}\r\n{4}\r\nGame folder {5} (md5 {6})\r\nTABMP folder {7}\r\nCreated {8}\r\n", TABMP.ModInfo.Version, 10, text, _s.Name, InstallSummary(out ok), _gameDir, GameMd5(), _modDir, DateTime.Now, set.Text, withRuns ? $"{list.Count} included in full" : ((set.Dir == null) ? $"{list.Count}, text files only" : "text files only (in the players' runs folders)"));
					streamWriter.Write(_scrub ? (Scrub(text3) + "Privacy: user name, PC name, user folder and public addresses hidden\r\n") : text3);
				}
				long kb = new FileInfo(text2).Length / 1024;
				BeginInvoke((Action)delegate
				{
					_dOut.Text = $"Bug report saved on your desktop ({(double)kb / 1024.0:0.0} MB)." + (withRuns ? " It has the recordings: upload it where you were asked to (it's usually too large for GitHub)." : "");
					_dOut.ForeColor = Theme.Good;
					// the recordings are only for when asked: the box turns itself off again
					if (_dWithRuns != null)
					{
						_dWithRuns.Checked = false;
					}
				});
				try
				{
					Process.Start("explorer.exe", "/select,\"" + text2 + "\"");
				}
				catch
				{
				}
			}
			catch (Exception ex)
			{
				Exception e = ex;
				BeginInvoke((Action)delegate
				{
					_dOut.Text = "The bug report failed: " + e.Message;
					_dOut.ForeColor = Theme.Bad;
				});
			}
		});
	}

	/// <summary>The role of the last game from the newest log's name (host, client, solo), for the report's name.</summary>
	private string LastRole()
	{
		try
		{
			foreach (FileInfo item in (from f in new DirectoryInfo(LogDir.Of(_modDir)).GetFiles("TABMP_*.log")
				where !f.Name.EndsWith(".prev.log", StringComparison.OrdinalIgnoreCase)
				where f.Name.StartsWith("TABMP_host_") || f.Name.StartsWith("TABMP_join_") || f.Name.StartsWith("TABMP_record_") || f.Name.StartsWith("TABMP_menu")
				orderby f.LastWriteTimeUtc descending
				select f).ToList())
			{
				if (item.Name.StartsWith("TABMP_host_"))
				{
					return "host";
				}
				if (item.Name.StartsWith("TABMP_join_"))
				{
					return "client";
				}
				if (item.Name.StartsWith("TABMP_record_"))
				{
					return "solo";
				}
				string text;
				using (FileStream stream = new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
				{
					using StreamReader streamReader = new StreamReader(stream);
					text = streamReader.ReadToEnd();
				}
				int num = Math.Max(text.LastIndexOf("co-op HOST", StringComparison.Ordinal), text.LastIndexOf("harness in the running game - host", StringComparison.Ordinal));
				int num2 = Math.Max(text.LastIndexOf("co-op CLIENT", StringComparison.Ordinal), text.LastIndexOf("harness in the running game - join", StringComparison.Ordinal));
				if (num >= 0 || num2 >= 0)
				{
					return (num > num2) ? "host" : "client";
				}
			}
		}
		catch
		{
		}
		return "unknown role";
	}

	/// <summary>
	/// Anonymizes text: the user folder, user name and PC name, and public IPv4 addresses (private, loopback, link-local
	/// and carrier-grade NAT addresses are kept, since they help with connection problems).
	/// </summary>
	private static string Scrub(string t)
	{
		return TABMP.Privacy.Scrub(t);
	}

	/// <summary>Adds a file to the report (text files anonymized when <see cref="_scrub"/> is on); files in use are read shared.</summary>
	private static void Add(ZipArchive z, string path, string name)
	{
		try
		{
			bool flag = Path.GetExtension(path).Equals(".ini", StringComparison.OrdinalIgnoreCase);
			if ((_scrub && TextTypes.Contains(Path.GetExtension(path).ToLowerInvariant())) || flag)
			{
				string t;
				using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
				{
					using StreamReader streamReader = new StreamReader(stream);
					t = streamReader.ReadToEnd();
				}
				using StreamWriter streamWriter = new StreamWriter(z.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				// the settings' passwords never go into a report
				if (flag)
				{
					t = TABMP.Privacy.HidePasswords(t);
				}
				streamWriter.Write(_scrub ? Scrub(t) : t);
				return;
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using Stream destination = z.CreateEntry(name, CompressionLevel.Optimal).Open();
			fileStream.CopyTo(destination);
		}
		catch
		{
		}
	}

	/// <summary>A line on the install: missing mod files, an unsupported game build, or OK with the versions.</summary>
	private string InstallSummary(out bool ok)
	{
		List<string> list = new List<string>();
		string[] array = new string[3] { "TABMP.Multiplayer.dll", "0Harmony.dll", "Mono.Cecil.dll" };
		foreach (string text in array)
		{
			if (!File.Exists(Path.Combine(_modDir, text)))
			{
				list.Add(text + " missing");
			}
		}
		string text2 = "?";
		try
		{
			text2 = FileVersionInfo.GetVersionInfo(Path.Combine(_gameDir, "TheyAreBillions.exe")).FileVersion;
		}
		catch
		{
		}
		if (list.Count > 0)
		{
			ok = false;
			return "Install problem: " + string.Join(", ", list) + " - copy all the TABMP files again";
		}
		GameFolder.Describe(_gameDir, out ok);
		if (!ok)
		{
			return "Game folder problem: " + _gameDir + " doesn't have a build TABMP knows (" + ModInfo.SupportedList + ") - pick the game folder on About / install";
		}
		return "Install OK  ·  They Are Billions " + text2 + ("  ·  TABMP " + TABMP.ModInfo.Version + "  ·  Game folder: ") + _gameDir;
	}

	/// <summary>Changes the game folder, saves it and rebuilds the About page.</summary>
	private void SetGameDir(string d)
	{
		if (d != null)
		{
			_gameDir = GameFolder.Normalize(d);
			GameFolder.Save(_modDir, _gameDir);
			_installLine.Text = InstallSummary(out var ok);
			_installLine.ForeColor = (ok ? Theme.Sub : Theme.Bad);
			bool visible = _pages["about"].Visible;
			Panel panel = _pages["about"];
			Panel panel2 = BuildAbout();
			if (Math.Abs(_k - 1f) > 0.01f)
			{
				panel2.Scale(new SizeF(_k, _k));
			}
			panel2.Dock = DockStyle.Fill;
			panel2.Visible = visible;
			_content.Controls.Add(panel2);
			_pages["about"] = panel2;
			_content.Controls.Remove(panel);
			panel.Dispose();
		}
	}

	/// <summary>Builds the About / install page.</summary>
	private Panel BuildAbout()
	{
		Panel panel = Page("About / install", null);
		Panel panel2 = Theme.CardPanel("Game folder", 28, 70, 712, 146);
		panel2.Controls.Add(Theme.L(_gameDir, 16, 46, Theme.Bold, Theme.Text, 680));
		bool good2;
		string t = GameFolder.Describe(_gameDir, out good2);
		panel2.Controls.Add(Theme.L(t, 16, 72, Theme.Body, good2 ? Theme.Good : Theme.Bad, 680));
		Button button = Theme.Btn("Change...", 16, 104, 120, 30);
		Button button2 = Theme.Btn("Find automatically", 144, 104, 160, 30);
		Label findNote = Theme.L("", 316, 110, Theme.Small, Theme.Sub, 380);
		Theme.Tip.SetToolTip(button, "Pick the folder They Are Billions is installed in (the one with TheyAreBillions.exe). The TABMP files can stay anywhere.");
		Theme.Tip.SetToolTip(button2, "Looks for the game: the folders above the launcher, GOG's and Steam's install entries, Windows' installed programs and the usual folders.");
		button.Click += delegate
		{
			SetGameDir(GameFolder.Browse(this, _gameDir, "Pick the They Are Billions folder (the one with TheyAreBillions.exe)"));
		};
		button2.Click += delegate
		{
			findNote.Text = "Looking...";
			Refresh();
			List<string> list = GameFolder.Detect(_modDir);
			if (list.Count == 0)
			{
				findNote.Text = "Not found - use Change... to pick the folder.";
				findNote.ForeColor = Theme.Bad;
			}
			else
			{
				if (list.Count > 1)
				{
					Theme.Tip.SetToolTip(findNote, "Found:\n" + string.Join("\n", list));
				}
				if (!string.Equals(list[0], _gameDir, StringComparison.OrdinalIgnoreCase))
				{
					SetGameDir(list[0]);
				}
				else
				{
					findNote.Text = ((list.Count == 1) ? "This is the only game folder found." : $"Found {list.Count} game folders; this one is the best match.");
					findNote.ForeColor = Theme.Sub;
				}
			}
		};
		Control[] array = new Control[3] { button, button2, findNote };
		foreach (Control value in array)
		{
			panel2.Controls.Add(value);
		}
		panel.Controls.Add(panel2);
		Panel c = Theme.CardPanel("Install check", 28, 228, 712, 244);
		int y = 48;
		string text = Path.Combine(_gameDir, "TheyAreBillions.exe");
		string text2 = "?";
		try
		{
			text2 = FileVersionInfo.GetVersionInfo(text).FileVersion;
		}
		catch
		{
		}
		Row("Game version", File.Exists(text) ? text2 : "TheyAreBillions.exe not found", File.Exists(text));
		string text3 = GameMd5();
		Row("Game fingerprint", (text3 == null) ? "?" : (text3.Substring(0, 12) + "...  (must match the other players')"), text3 != null && good2);
		Row("TABMP", string.Format("{0}, network protocol {1}", (TABMP.ModInfo.Version), 10), good: true);
		string[] array2 = new string[3] { "TABMP.Multiplayer.dll", "0Harmony.dll", "Mono.Cecil.dll" };
		foreach (string text4 in array2)
		{
			string path = Path.Combine(_modDir, text4);
			string text5 = "missing";
			if (File.Exists(path))
			{
				try
				{
					using MD5 mD = MD5.Create();
					text5 = string.Concat("ok  (", string.Concat(from b in mD.ComputeHash(File.ReadAllBytes(path)).Take(6)
						select b.ToString("x2")), "...)");
				}
				catch
				{
					text5 = "unreadable";
				}
			}
			Row(text4, text5, text5.StartsWith("ok") || text5.StartsWith("not included"));
		}
		Row("TABMP folder", _modDir, good: true);
		panel.Controls.Add(c);
		Panel panel3 = Theme.CardPanel("Updates", 28, 484, 712, 92);   // 0.14.8: the "Playing over the internet" card above it is gone
		DarkCheck chk = Theme.Check("Check for a new TABMP version when the launcher starts", _s.CheckUpdates, 16, 42, 540);
		chk.CheckedChanged += delegate
		{
			_s.CheckUpdates = chk.Checked;
		};
		Button button3 = Theme.Btn("Check now", 586, 38, 110, 28);
		_updStatus = Theme.L("", 16, 66, Theme.Small, Theme.Sub, 560);
		button3.Click += delegate
		{
			CheckForUpdate(userAsked: true);
		};
		panel3.Controls.Add(chk);
		panel3.Controls.Add(button3);
		panel3.Controls.Add(_updStatus);
		panel.Controls.Add(panel3);
		return panel;
		void Row(string k, string v, bool good)
		{
			c.Controls.Add(Theme.L(k, 16, y, Theme.Body, Theme.Sub, 200));
			c.Controls.Add(Theme.L(v, 220, y, Theme.Body, good ? Theme.Text : Theme.Bad, 470));
			y += 26;
		}
	}
}
