using System;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;

namespace MegaCrit.Sts2.Core.Platform.Ios;

/// <summary>
/// Bootstraps all statically woven built-in mods (18-21 ClaudeFool, 26 P4Yu, 27 P3Makoto, 28 P3CardArt, 29 P5Joker, 30 P5CardArt)
/// with zero runtime Harmony or dynamic assembly loading.
/// </summary>
public static class BuiltInModBootstrap
{
	private static bool _initialized;

	public static void InitializeAll()
	{
		if (_initialized)
		{
			return;
		}
		if (CommandLineHelper.HasArg("no-builtin-mods"))
		{
			Log.Info("[BuiltInModBootstrap] --no-builtin-mods set, skipping built-in mod init.");
			return;
		}
		_initialized = true;

		EnsureDefaultClaudeFoolSettings();

		RunSafe("ClaudeFool", global::ClaudeFool.Mod.Initialize);
		RunSafe("P3CardArt", global::P3CardArt.ModEntry.Init);
		RunSafe("P5CardArt", global::P5CardArt.ModEntry.Init);
		RunSafe("P4Yu", global::P4Yu.ModEntry.Init);
		RunSafe("P3Makoto", global::P3Makoto.ModEntry.Init);
		RunSafe("P5Joker", global::P5Joker.ModEntry.Init);
	}

	private static void EnsureDefaultClaudeFoolSettings()
	{
		try
		{
			const string userPath = "user://claude_fool_settings.json";
			const string defaultPath = "res://claude_fool/default_settings.json";
			if (!FileAccess.FileExists(userPath) && FileAccess.FileExists(defaultPath))
			{
				string content = FileAccess.GetFileAsString(defaultPath);
				if (!string.IsNullOrWhiteSpace(content))
				{
					using FileAccess f = FileAccess.Open(userPath, FileAccess.ModeFlags.Write);
					f?.StoreString(content);
					Log.Info("[BuiltInModBootstrap] Seeded default claude_fool_settings.json from bundled user config.");
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn($"[BuiltInModBootstrap] Could not seed claude_fool_settings.json: {ex.Message}");
		}
	}

	private static void RunSafe(string name, Action init)
	{
		try
		{
			Log.Info($"[BuiltInModBootstrap] Initializing built-in mod: {name}");
			init();
		}
		catch (Exception ex)
		{
			Log.Error($"[BuiltInModBootstrap] Failed initializing {name}: {ex}");
		}
	}
}

/// <summary>
/// Compile-time replacement for the P4Yu + P5Joker CharSelectBgPatch Transpilers.
/// </summary>
public static class PortCharSelectBg
{
	public static Control InstantiateBackground(PackedScene scene, PackedScene.GenEditState editState)
	{
		if (scene.ResourcePath == "res://scenes/screens/char_select/char_select_bg_ironclad.tscn")
		{
			return global::P4Yu.CharSelectBgPatch.InstantiateBackground(scene, editState);
		}
		if (scene.ResourcePath == "res://scenes/screens/char_select/char_select_bg_silent.tscn")
		{
			return global::P5Joker.CharSelectBgPatch.InstantiateBackground(scene, editState);
		}
		return scene.Instantiate<Control>(editState);
	}
}
