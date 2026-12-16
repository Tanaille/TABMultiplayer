using System.Linq;

namespace TABMP;

/// <summary>The mod's version and the game builds it supports.</summary>
public static class ModInfo
{
	/// <summary>The mod version. Both players must run the same one (checked when they connect).</summary>
	public const string Version = "0.20.2";

	/// <summary>The mod's name, as shown in window titles, the firewall rule and the router's port mapping.</summary>
	public const string ProductName = "They Are Billions Unofficial Multiplayer Mod";

	/// <summary>The launcher's file name (the game runs inside the launcher's process).</summary>
	public const string LauncherExe = ProductName + ".exe";

	/// <summary>The launcher's file name up to 0.13.8, still recognised (an install updated from an older version can have it).</summary>
	public const string OldLauncherExe = "They Are Billions Multiplayer.exe";

	/// <summary>The launcher in a mod folder: the current name, or the old one if only that exists.</summary>
	public static string LauncherPath(string modDir)
	{
		string path = System.IO.Path.Combine(modDir, LauncherExe);
		string old = System.IO.Path.Combine(modDir, OldLauncherExe);
		return (!System.IO.File.Exists(path) && System.IO.File.Exists(old)) ? old : path;
	}

	/// <summary>md5 of the GOG V1.1.4 exe the mod was first made for.</summary>
	public const string ExpectedExeMd5 = "9de0e110979177fb693f9a99d4eff8bd";

	public static readonly GameBuild[] Builds = new GameBuild[2]
	{
		new GameBuild("GOG V1.1.4", "gog", "9de0e110979177fb693f9a99d4eff8bd", "TABMP.namemap.tsv", "#=qub0OMQmceqNWz07e4$9CERgFgW$GVbWh2NDKUFCAGao=", "#=z3xcWAV3_mGT2yJchTFijanb_0dyK", new(string, string)[4]
		{
			("STEAMWORKS.NET", "92ae3ec679dc4ea9a8f5ae5bcc63fe4e"),
			("DXVISION", "9d477dd4a6e04427ac2f17d0bb60b1a0"),
			("DXPLATFORM_DESKTOP", "655f9caf88cf4326b0a75c203357ac58"),
			("ICSHARPCODE.SHARPZIPLIB", "a4679b7a21754591b761883fd2217c33")
		}),
		new GameBuild("Steam", "steam", "d52a88b671ea5df1871c91d6e9ae00b3", "TABMP.namemap.steam.tsv", "#=qfkZ$KkimwzG_5GjOFAkJH7Cbg6LrXJCCJODXq7ULSO4=", "#=zLZJVJ$mZG6JmlMzzA9FzJP3atSnF", new(string, string)[4]
		{
			("STEAMWORKS.NET", "dd64f0b32b994eb3ba7dd334c48bd40f"),
			("DXVISION", "b9a9b1ca9f93492687e026fb08597a75"),
			("DXPLATFORM_DESKTOP", "2e1a46ead7a4460ababa0e338efe2ccb"),
			("ICSHARPCODE.SHARPZIPLIB", "3822cc7909fd4dfdac2ffabd4f86c34a")
		})
	};

	/// <summary>The build of the running game (set at start by <see cref="Boot"/>).</summary>
	public static GameBuild Build { get; set; } = Builds[0];


	public static string SupportedList => string.Join(" or ", Builds.Select((GameBuild b) => b.Name));

	/// <summary>The supported build with this exe md5, or null.</summary>
	public static GameBuild BuildFor(string exeMd5)
	{
		return Builds.FirstOrDefault((GameBuild b) => b.Md5 == exeMd5);
	}
}
