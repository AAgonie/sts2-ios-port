using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace MegaCrit.Sts2.Core.Platform.Ios;

/// <summary>
/// Built-in compile-time replacements for unlock_all (Mod 13) and touch QuickSL (Mod 11).
/// Zero Harmony / zero runtime code generation.
/// </summary>
public static class PortFeatures
{
	private static ProgressState? _unlockedProgress;

	private static bool _quickSlInProgress;

	/// <summary>
	/// Automatically unlocks all characters, cards, relics, potions, epochs, and ascensions
	/// for the active profile (replaces mod 13 unlock_all).
	/// </summary>
	public static void EnsureUnlockAll()
	{
		try
		{
			SaveManager instance = SaveManager.Instance;
			ProgressState progress = instance.Progress;
			if (_unlockedProgress == progress)
			{
				return;
			}
			CmdResult cmdResult = new UnlockConsoleCmd().Process(null, new string[1] { "all" });
			if (!cmdResult.success)
			{
				Log.Warn($"[PortFeatures/unlock_all] Profile {instance.CurrentProfileId} unlock failed: {cmdResult.msg}");
				return;
			}
			_unlockedProgress = progress;
			Log.Info($"[PortFeatures/unlock_all] Profile {instance.CurrentProfileId} unlocked all content.");
		}
		catch (Exception ex)
		{
			Log.Error($"[PortFeatures/unlock_all] Exception during auto-unlock: {ex}");
		}
	}

	public static string GetQuickSlLabel()
	{
		string? lang = LocManager.Instance?.Language;
		if (lang != null && (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) || lang.Equals("zhs", StringComparison.OrdinalIgnoreCase) || lang.Equals("zht", StringComparison.OrdinalIgnoreCase)))
		{
			return "快速重读";
		}
		return "Quick SL";
	}

	/// <summary>
	/// Reloads the current run directly from the last saved room state WITHOUT instantiating NMainMenu.
	/// Avoids the heavy ReturnToMainMenu -> NMainMenu -> LoadRun double-allocation spike on iOS.
	/// Replaces mod 11 QuickSL without hotkeys or JmcModLib.
	/// </summary>
	public static async Task ExecuteQuickSlAsync()
	{
		if (_quickSlInProgress)
		{
			return;
		}
		_quickSlInProgress = true;
		try
		{
			Log.Info("[PortFeatures/QuickSL] Starting direct quick reload of current run...");
			IosMobileAdapter.LogDiag("QuickSL:start");
			NHoverTipSet.Clear();
			NRunMusicController.Instance?.StopMusic();
			NAudioManager.Instance?.StopMusic();

			// Fast 0.18s neutral fade (no character embark cutscene)
			await NGame.Instance.Transition.FadeOut(0.18f, "res://materials/transitions/fade_transition_mat.tres");
			IosMobileAdapter.LogDiag("QuickSL:after_fadeout");

			// Clean up run state FIRST while NRun / NMapScreen are still alive so events unsubscribe cleanly
			RunManager.Instance.CleanUp();
			MegaCrit.Sts2.Core.Nodes.CommonUi.NModalContainer.Instance?.Clear();

			// Free old NRun scene tree and wait 2 frames so Godot/Metal reclaim scene nodes & textures
			NGame.Instance.RootSceneContainer.ClearCurrentScene();
			await NGame.Instance.AwaitProcessFrame();
			await NGame.Instance.AwaitProcessFrame();

			// Wait for any in-flight save before reading current_run.save
			Task? saveTask = SaveManager.Instance.CurrentRunSaveTask;
			if (saveTask != null)
			{
				try
				{
					await saveTask;
				}
				catch (Exception ex)
				{
					Log.Error($"[PortFeatures/QuickSL] Save task failed before reload: {ex}");
				}
			}

			// Trim transient mod texture caches & GC while keeping RunSet/Act cached (zero unload+reload churn)
			IosMobileAdapter.TrimMemoryOnIos();
			await NGame.Instance.AwaitProcessFrame();
			IosMobileAdapter.LogDiag("QuickSL:after_trim");

			ReadSaveResult<SerializableRun> readResult = SaveManager.Instance.LoadRunSave();
			if (readResult == null || !readResult.Success || readResult.SaveData == null)
			{
				Log.Warn($"[PortFeatures/QuickSL] No readable run save found (status={readResult?.Status}); returning to main menu.");
				await NGame.Instance.ReturnToMainMenu();
				return;
			}

			SerializableRun serializableRun = readResult.SaveData;
			RunState runState = RunState.FromSerializable(serializableRun);
			await RunManager.Instance.SetUpSavedSingleplayer(runState, serializableRun);
			IosMobileAdapter.LogDiag("QuickSL:after_setup");

			Log.Info($"[PortFeatures/QuickSL] Reloading {runState.GameMode} run with character: {serializableRun.Players[0].CharacterId}");
			NGame.Instance.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
			await NGame.Instance.LoadRun(runState, serializableRun.PreFinishedRoom);
			await NGame.Instance.Transition.FadeIn(0.35f);
			IosMobileAdapter.LogDiag("QuickSL:done");
			Log.Info("[PortFeatures/QuickSL] Direct quick reload complete.");
		}
		catch (Exception ex)
		{
			Log.Error($"[PortFeatures/QuickSL] Failed to reload run: {ex}");
			IosMobileAdapter.LogDiag($"QuickSL:ERROR {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
			RunManager.Instance.CleanUp();
			await NGame.Instance.ReturnToMainMenu();
		}
		finally
		{
			_quickSlInProgress = false;
		}
	}
}
