using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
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
	/// Reloads the current run from the last saved room state (equivalent to Save &amp; Quit -> Continue).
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
			Log.Info("[PortFeatures/QuickSL] Starting quick reload of current run...");
			NHoverTipSet.Clear();
			NRunMusicController.Instance?.StopMusic();
			await NGame.Instance.ReturnToMainMenu();
			MegaCrit.Sts2.Core.Nodes.CommonUi.NModalContainer.Instance?.Clear();

			ReadSaveResult<SerializableRun> readResult = SaveManager.Instance.LoadRunSave();
			if (readResult == null || !readResult.Success || readResult.SaveData == null)
			{
				Log.Warn($"[PortFeatures/QuickSL] No readable run save found (status={readResult?.Status}); staying on main menu.");
				return;
			}

			NAudioManager.Instance?.StopMusic();
			SerializableRun serializableRun = readResult.SaveData;
			RunState runState = RunState.FromSerializable(serializableRun);
			await RunManager.Instance.SetUpSavedSingleplayer(runState, serializableRun);
			Log.Info($"[PortFeatures/QuickSL] Reloading {runState.GameMode} run with character: {serializableRun.Players[0].CharacterId}");
			// Use fast neutral fade instead of CharacterSelectTransitionPath so character mods (e.g. P4Yu Embark)
			// do not play a 2s embark cutscene during QuickSL.
			await NGame.Instance.Transition.FadeOut(0.18f, "res://materials/transitions/fade_transition_mat.tres");
			NGame.Instance.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
			await NGame.Instance.LoadRun(runState, serializableRun.PreFinishedRoom);
			await NGame.Instance.Transition.FadeIn(0.35f);
			Log.Info("[PortFeatures/QuickSL] Quick reload complete.");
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
