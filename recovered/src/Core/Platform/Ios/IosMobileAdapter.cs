using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Saves;

namespace MegaCrit.Sts2.Core.Platform.Ios;

/// <summary>
/// Handles iPhone 17 (19.5:9 + Dynamic Island / Home Indicator safe area) layout adaptation
/// and mobile touch input ergonomics for the iOS 27 port.
/// </summary>
public static class IosMobileAdapter
{
	public readonly record struct SafeInsets(float Left, float Top, float Right, float Bottom)
	{
		public bool IsZero => Left <= 0.5f && Top <= 0.5f && Right <= 0.5f && Bottom <= 0.5f;
	}

	private static readonly Dictionary<ulong, (float Left, float Top, float Right, float Bottom, Vector2 Pos)> _baseOffsets = new Dictionary<ulong, (float, float, float, float, Vector2)>();

	private static bool? _simulateIphone17;

	public static bool SimulateIphone17
	{
		get
		{
			_simulateIphone17 ??= CommandLineHelper.HasArg("simulate-iphone17");
			return _simulateIphone17.Value;
		}
	}

	public static bool IsStrictlyIos => OS.HasFeature("ios");

	public static bool IsAndroidRuntime => OS.HasFeature("android");

	public static bool IsIosRuntime => IsStrictlyIos || IsAndroidRuntime;

	public static bool IsMobileTouch => IsIosRuntime || OS.HasFeature("mobile") || DisplayServer.IsTouchscreenAvailable() || SimulateIphone17;

	/// <summary>
	/// Applies iOS Retina performance tuning:
	/// - Disables 2D/3D MSAA (invisible on 460 PPI 3x Retina displays, eliminates 2x-4x TBDR bandwidth & mid-frame tile-resolve stalls).
	/// - Disables full-screen debanding pass on iOS.
	/// </summary>
	public static void ApplyIosPerformanceProfile(Window? window, SettingsSave? settings)
	{
		if (!IsIosRuntime)
		{
			return;
		}
		if (window != null && GodotObject.IsInstanceValid(window))
		{
			Rid viewportRid = window.GetViewportRid();
			RenderingServer.ViewportSetMsaa2D(viewportRid, RenderingServer.ViewportMsaa.Disabled);
			RenderingServer.ViewportSetMsaa3D(viewportRid, RenderingServer.ViewportMsaa.Disabled);
			RenderingServer.ViewportSetUseDebanding(viewportRid, false);
		}
		if (settings != null && settings.Msaa > 0)
		{
			Log.Info($"[IosMobileAdapter] Overriding MSAA {settings.Msaa}x -> 0 (Disabled) for iOS Retina Metal performance.");
			settings.Msaa = 0;
		}
	}

	/// <summary>
	/// Returns Dynamic Island / Home Indicator / iPhone 17 rounded-corner safe insets mapped to logical viewport coordinates.
	/// Guarantees minimum corner clearance even on the side opposite the Dynamic Island and along the top curved glass bezel.
	/// </summary>
	public static SafeInsets GetLogicalSafeInsets(Viewport? viewport)
	{
		if (viewport == null)
		{
			return default;
		}
		if (SimulateIphone17 && !IsIosRuntime)
		{
			// Simulated iPhone 17 landscape (2622x1206 @ 3x) with rounded-corner margins
			return new SafeInsets(Left: 140f, Top: 16f, Right: 128f, Bottom: 54f);
		}
		if (!IsIosRuntime && !OS.HasFeature("android"))
		{
			return default;
		}
		Vector2I screenSize = DisplayServer.WindowGetSize();
		if (screenSize.X <= 0 || screenSize.Y <= 0)
		{
			screenSize = DisplayServer.ScreenGetSize();
		}
		if (screenSize.X <= 0 || screenSize.Y <= 0)
		{
			return default;
		}
		Rect2I safeArea = DisplayServer.GetDisplaySafeArea();
		if (safeArea.Size.X <= 0 || safeArea.Size.Y <= 0)
		{
			return default;
		}
		Vector2 logicalSize = viewport.GetVisibleRect().Size;
		float sx = logicalSize.X / (float)screenSize.X;
		float sy = logicalSize.Y / (float)screenSize.Y;
		float left = MathF.Max(0f, safeArea.Position.X * sx);
		float top = MathF.Max(0f, safeArea.Position.Y * sy);
		float right = MathF.Max(0f, (screenSize.X - (safeArea.Position.X + safeArea.Size.X)) * sx);
		float bottom = MathF.Max(0f, (screenSize.Y - (safeArea.Position.Y + safeArea.Size.Y)) * sy);
		if (IsStrictlyIos)
		{
			// iPhone 17 rounded corners (~55pt squircle) & top-right Control Center gesture zone need explicit corner floor
			left = MathF.Max(left, 118f);
			right = MathF.Max(right, 128f);
			top = MathF.Max(top, 16f);
			bottom = MathF.Max(bottom, 54f);
		}
		else if (IsAndroidRuntime)
		{
			// Android flagship landscape (e.g. OnePlus 15 ~19.5:9 OLED + punch-hole + bottom gesture bar):
			// DisplayServer.GetDisplaySafeArea() provides the exact punch-hole side inset;
			// keep gentle corner/gesture-bar floors so HUD never clips rounded corners or the home pill.
			left = MathF.Max(left, 48f);
			right = MathF.Max(right, 48f);
			top = MathF.Max(top, 12f);
			bottom = MathF.Max(bottom, 32f);
		}
		return new SafeInsets(left, top, right, bottom);
	}

	public static Vector2 GetBackButtonSafeOffset(Viewport? viewport)
	{
		if (!IsMobileTouch)
		{
			return Vector2.Zero;
		}
		SafeInsets insets = GetLogicalSafeInsets(viewport);
		if (insets.IsZero)
		{
			return Vector2.Zero;
		}
		// BackButton is already ~244px above the bottom edge (offset_bottom = -244),
		// so only horizontal safe-area clearance is needed (avoids overlapping CardLibrary sidebar items).
		return new Vector2(insets.Left * 0.85f, 0f);
	}

	public static Vector2 GetProceedButtonSafeOffset(Viewport? viewport)
	{
		if (!IsMobileTouch)
		{
			return Vector2.Zero;
		}
		SafeInsets insets = GetLogicalSafeInsets(viewport);
		if (insets.IsZero)
		{
			return Vector2.Zero;
		}
		return new Vector2(-insets.Right * 0.75f, -insets.Bottom * 0.55f);
	}

	private static (float Left, float Top, float Right, float Bottom, Vector2 Pos) GetOrRecordBase(Control ctrl)
	{
		ulong id = ctrl.GetInstanceId();
		if (!_baseOffsets.TryGetValue(id, out var saved))
		{
			saved = (ctrl.OffsetLeft, ctrl.OffsetTop, ctrl.OffsetRight, ctrl.OffsetBottom, ctrl.Position);
			_baseOffsets[id] = saved;
			ctrl.TreeExiting += () => _baseOffsets.Remove(id);
		}
		return saved;
	}

	public static void ApplyTopBarSafeArea(NTopBar topBar)
	{
		if (!IsMobileTouch || !GodotObject.IsInstanceValid(topBar))
		{
			return;
		}
		SafeInsets insets = GetLogicalSafeInsets(topBar.GetViewport());
		if (insets.IsZero)
		{
			return;
		}
		// Horizontal insets (>= 118/128px) already clear the iPhone 17 rounded top corners;
		// keep vertical offset minimal so icons stay flush inside the 100px stone BgImage without protruding.
		const float topPad = 2f;
		if (topBar.LeftContainer != null && GodotObject.IsInstanceValid(topBar.LeftContainer))
		{
			var b = GetOrRecordBase(topBar.LeftContainer);
			topBar.LeftContainer.OffsetLeft = b.Left + insets.Left;
			topBar.LeftContainer.OffsetRight = b.Right + insets.Left;
			topBar.LeftContainer.OffsetTop = b.Top + topPad;
			topBar.LeftContainer.OffsetBottom = b.Bottom + topPad;
		}
		if (topBar.RightContainer != null && GodotObject.IsInstanceValid(topBar.RightContainer))
		{
			var b = GetOrRecordBase(topBar.RightContainer);
			topBar.RightContainer.OffsetLeft = b.Left - insets.Right;
			topBar.RightContainer.OffsetRight = b.Right - insets.Right;
			topBar.RightContainer.OffsetTop = b.Top + topPad;
			topBar.RightContainer.OffsetBottom = b.Bottom + topPad;
		}
		// Keep top-right buttons wider for thumb taps while staying <= 78px tall so they fit cleanly inside the stone bar.
		Vector2 touchMin = new Vector2(86f, 78f);
		if (topBar.Map != null && GodotObject.IsInstanceValid(topBar.Map))
		{
			topBar.Map.CustomMinimumSize = touchMin;
		}
		if (topBar.Deck != null && GodotObject.IsInstanceValid(topBar.Deck))
		{
			topBar.Deck.CustomMinimumSize = touchMin;
		}
		if (topBar.Pause != null && GodotObject.IsInstanceValid(topBar.Pause))
		{
			topBar.Pause.CustomMinimumSize = touchMin;
		}
	}

	public static void ApplyRelicInventorySafeArea(NRelicInventory relicInventory)
	{
		if (!IsMobileTouch || !GodotObject.IsInstanceValid(relicInventory))
		{
			return;
		}
		SafeInsets insets = GetLogicalSafeInsets(relicInventory.GetViewport());
		if (insets.IsZero)
		{
			return;
		}
		var b = GetOrRecordBase(relicInventory);
		relicInventory.OffsetLeft = b.Left + insets.Left;
		relicInventory.OffsetRight = b.Right - insets.Right;
		relicInventory.OffsetTop = b.Top + 2f;
	}

	/// <summary>
	/// Moves bottom-left corner controls (such as the "View Upgrades" checkbox) inward
	/// from the iPhone 17 rounded bottom-left bezel and enlarges their touch hit target.
	/// </summary>
	public static void ApplyBottomLeftCornerSafeArea(Control? control)
	{
		if (!IsMobileTouch || control == null || !GodotObject.IsInstanceValid(control))
		{
			return;
		}
		SafeInsets insets = GetLogicalSafeInsets(control.GetViewport());
		if (insets.IsZero)
		{
			return;
		}
		var b = GetOrRecordBase(control);
		float leftPad = insets.Left * 0.85f;
		float bottomPad = insets.Bottom * 0.9f;
		control.OffsetLeft = b.Left + leftPad;
		control.OffsetRight = b.Right + leftPad + 24f;
		control.OffsetTop = b.Top - bottomPad - 8f;
		control.OffsetBottom = b.Bottom - bottomPad;
		if (control.CustomMinimumSize.Y < 72f)
		{
			control.CustomMinimumSize = new Vector2(MathF.Max(control.CustomMinimumSize.X, 280f), 72f);
		}
	}

	/// <summary>
	/// Adapts the Card Library (Compendium) screen so its left filter sidebar clears the
	/// iPhone 17 Dynamic Island & bottom-left rounded corner, while extending the sidebar
	/// backdrop seamlessly to the left edge.
	/// </summary>
	public static void ApplyCardLibrarySafeArea(Control library)
	{
		if (!IsMobileTouch || !GodotObject.IsInstanceValid(library))
		{
			return;
		}
		SafeInsets insets = GetLogicalSafeInsets(library.GetViewport());
		if (insets.IsZero)
		{
			return;
		}
		Control? sidebar = library.GetNodeOrNull<Control>("Sidebar");
		if (sidebar != null && GodotObject.IsInstanceValid(sidebar))
		{
			var b = GetOrRecordBase(sidebar);
			sidebar.OffsetRight = b.Right + insets.Left;
			MarginContainer? mc = sidebar.GetNodeOrNull<MarginContainer>("MarginContainer");
			if (mc != null && GodotObject.IsInstanceValid(mc))
			{
				mc.AddThemeConstantOverride("margin_left", 16 + (int)MathF.Ceiling(insets.Left));
				mc.AddThemeConstantOverride("margin_top", 20);
				mc.AddThemeConstantOverride("margin_bottom", 16 + (int)MathF.Ceiling(insets.Bottom * 0.75f));
			}
		}
		Control? cardGrid = library.GetNodeOrNull<Control>("CardGrid");
		if (cardGrid != null && GodotObject.IsInstanceValid(cardGrid))
		{
			var b = GetOrRecordBase(cardGrid);
			cardGrid.OffsetLeft = b.Left + insets.Left;
			cardGrid.OffsetRight = b.Right - insets.Right * 0.55f;
		}
		Control? noResults = library.GetNodeOrNull<Control>("NoResultsLabel");
		if (noResults != null && GodotObject.IsInstanceValid(noResults))
		{
			var b = GetOrRecordBase(noResults);
			noResults.OffsetLeft = b.Left + insets.Left;
		}
		Control? cardCount = library.GetNodeOrNull<Control>("CardCountLabel");
		if (cardCount != null && GodotObject.IsInstanceValid(cardCount))
		{
			var b = GetOrRecordBase(cardCount);
			float rPad = insets.Right * 0.75f;
			float bPad = insets.Bottom * 0.75f;
			cardCount.OffsetLeft = b.Left - rPad;
			cardCount.OffsetRight = b.Right - rPad;
			cardCount.OffsetTop = b.Top - bPad;
			cardCount.OffsetBottom = b.Bottom - bPad;
		}
	}

	public static void ApplyCombatUiSafeArea(NCombatUi combatUi)
	{
		if (!IsMobileTouch || !GodotObject.IsInstanceValid(combatUi))
		{
			return;
		}
		SafeInsets insets = GetLogicalSafeInsets(combatUi.GetViewport());
		if (insets.IsZero)
		{
			return;
		}
		float leftPad = insets.Left * 0.9f;
		float rightPad = insets.Right * 0.9f;
		float bottomPad = insets.Bottom * 0.85f;

		if (combatUi.EnergyCounterContainer != null && GodotObject.IsInstanceValid(combatUi.EnergyCounterContainer))
		{
			var b = GetOrRecordBase(combatUi.EnergyCounterContainer);
			combatUi.EnergyCounterContainer.Position = new Vector2(b.Pos.X + leftPad, b.Pos.Y - bottomPad);
		}
		if (combatUi.EndTurnButton != null && GodotObject.IsInstanceValid(combatUi.EndTurnButton))
		{
			var b = GetOrRecordBase(combatUi.EndTurnButton);
			combatUi.EndTurnButton.OffsetLeft = b.Left - rightPad;
			combatUi.EndTurnButton.OffsetRight = b.Right - rightPad;
			combatUi.EndTurnButton.OffsetTop = b.Top - bottomPad;
			combatUi.EndTurnButton.OffsetBottom = b.Bottom - bottomPad;
		}
		if (combatUi.DrawPile != null && GodotObject.IsInstanceValid(combatUi.DrawPile))
		{
			var b = GetOrRecordBase(combatUi.DrawPile);
			combatUi.DrawPile.OffsetLeft = b.Left + leftPad;
			combatUi.DrawPile.OffsetRight = b.Right + leftPad;
			combatUi.DrawPile.OffsetTop = b.Top - bottomPad;
			combatUi.DrawPile.OffsetBottom = b.Bottom - bottomPad;
		}
		if (combatUi.DiscardPile != null && GodotObject.IsInstanceValid(combatUi.DiscardPile))
		{
			var b = GetOrRecordBase(combatUi.DiscardPile);
			combatUi.DiscardPile.OffsetLeft = b.Left - rightPad;
			combatUi.DiscardPile.OffsetRight = b.Right - rightPad;
			combatUi.DiscardPile.OffsetTop = b.Top - bottomPad;
			combatUi.DiscardPile.OffsetBottom = b.Bottom - bottomPad;
		}
		if (combatUi.ExhaustPile != null && GodotObject.IsInstanceValid(combatUi.ExhaustPile))
		{
			var b = GetOrRecordBase(combatUi.ExhaustPile);
			combatUi.ExhaustPile.OffsetLeft = b.Left - rightPad;
			combatUi.ExhaustPile.OffsetRight = b.Right - rightPad;
			combatUi.ExhaustPile.OffsetTop = b.Top - bottomPad;
			combatUi.ExhaustPile.OffsetBottom = b.Bottom - bottomPad;
		}
		if (combatUi.Hand != null && GodotObject.IsInstanceValid(combatUi.Hand))
		{
			var b = GetOrRecordBase(combatUi.Hand);
			combatUi.Hand.OffsetTop = b.Top - insets.Bottom * 1.10f;
			combatUi.Hand.OffsetBottom = b.Bottom - insets.Bottom * 1.10f;
		}
	}

	private static readonly object _diagLock = new object();
	private static bool _diagInstalled;
	private static IntPtr _physFootprintFn;
	private static bool _physFootprintResolved;
	private static IntPtr _edgeQueryCountFn;
	private static IntPtr _activeDeferredEdgesFn;
	private static bool _edgeDiagResolved;

	[DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "dlsym")]
	private static extern IntPtr NativeDlsym(IntPtr handle, string symbol);

	public static unsafe (int Edges, int QueryCount) GetEdgeDeferralDiag()
	{
		if (!IsStrictlyIos)
		{
			return (-1, -1);
		}
		try
		{
			if (!_edgeDiagResolved)
			{
				_edgeDiagResolved = true;
				IntPtr rtldDefault = new IntPtr(-2);
				_activeDeferredEdgesFn = NativeDlsym(rtldDefault, "sts2_get_active_deferred_edges");
				_edgeQueryCountFn = NativeDlsym(rtldDefault, "sts2_get_edge_query_count");
			}
			int edges = _activeDeferredEdgesFn != IntPtr.Zero
				? ((delegate* unmanaged[Cdecl]<int>)_activeDeferredEdgesFn)()
				: -1;
			int queries = _edgeQueryCountFn != IntPtr.Zero
				? ((delegate* unmanaged[Cdecl]<int>)_edgeQueryCountFn)()
				: -1;
			return (edges, queries);
		}
		catch
		{
			return (-1, -1);
		}
	}

	public static unsafe double GetPhysFootprintMb()
	{
		if (!IsIosRuntime)
		{
			return -1.0;
		}
		try
		{
			if (!_physFootprintResolved)
			{
				_physFootprintResolved = true;
				// RTLD_DEFAULT on Darwin/iOS is (void*)-2
				_physFootprintFn = NativeDlsym(new IntPtr(-2), "sts2_get_phys_footprint_mb");
			}
			if (_physFootprintFn != IntPtr.Zero)
			{
				return ((delegate* unmanaged[Cdecl]<double>)_physFootprintFn)();
			}
			return -1.0;
		}
		catch
		{
			return -1.0;
		}
	}

	public static void InstallDiagnostics()
	{
		if (_diagInstalled || !IsIosRuntime)
		{
			return;
		}
		_diagInstalled = true;
		AppDomain.CurrentDomain.UnhandledException += (_, e) =>
		{
			LogDiag($"UNHANDLED_EXCEPTION(terminating={e.IsTerminating}): {e.ExceptionObject}");
		};
		TaskScheduler.UnobservedTaskException += (_, e) =>
		{
			LogDiag($"UNOBSERVED_TASK_EXCEPTION: {e.Exception}");
		};
		LogDiag("DiagnosticsInstalled");
	}

	public static void LogDiag(string stage)
	{
		if (!IsIosRuntime)
		{
			return;
		}
		try
		{
			double physMb = GetPhysFootprintMb();
			double staticMb = OS.GetStaticMemoryUsage() / (1024.0 * 1024.0);
			double vramMb = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / (1024.0 * 1024.0);
			double gcMb = GC.GetTotalMemory(forceFullCollection: false) / (1024.0 * 1024.0);
			int cacheCount = PreloadManager.Cache.GetCacheKeys().Count();
			string edgeSuffix = string.Empty;
			if (IsStrictlyIos)
			{
				var (edges, queries) = GetEdgeDeferralDiag();
				edgeSuffix = edges >= 0
					? $" edges=0x{edges:x}(q={queries})"
					: $" edges=-1(q={queries})";
			}
			string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {stage} | phys={physMb:F1}MB static={staticMb:F1}MB vram={vramMb:F1}MB gc={gcMb:F1}MB cache={cacheCount}{edgeSuffix}";
			Log.Info("[IosDiag] " + line);
			string path = ProjectSettings.GlobalizePath("user://ios_debug.log");
			lock (_diagLock)
			{
				if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
				{
					File.WriteAllText(path, string.Empty);
				}
				File.AppendAllText(path, line + "\n");
			}
		}
		catch
		{
		}
	}

	/// <summary>
	/// Releases heavy cached mod textures and nudges GC during major scene transitions
	/// (such as returning to the main menu) to stay safely under iOS Jetsam limits.
	/// </summary>
	public static void TrimMemoryOnIos()
	{
		if (!IsIosRuntime)
		{
			return;
		}
		TrimModCache("P4Yu.P4Fx", global::P4Yu.P4Fx.ClearTexCache);
		TrimModCache("P5Joker.Fx", global::P5Joker.Fx.ClearTexCache);
		TrimModCache("P3Makoto.ThemeFx", global::P3Makoto.Vfx.ThemeFx.ClearTexCache);
		TrimModCache("P3Makoto.Personas", global::P3Makoto.Vfx.Personas.ClearTexCache);
		TrimModCache("P3Makoto.ShopAssets", global::P3Makoto.Vfx.ShopAssets.ClearTexCache);
		GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
		GC.WaitForPendingFinalizers();
		GC.Collect();
		Log.Info("[IosMobileAdapter] Trimmed memory for iOS Jetsam safety.");
	}

	private static void TrimModCache(string name, Action clearAction)
	{
		try
		{
			clearAction();
		}
		catch (Exception ex)
		{
			Log.Warn($"[IosMobileAdapter] TrimMemoryOnIos {name} cleanup failed: {ex.Message}");
		}
	}

	public static bool IsTwoFingerCancelTap(InputEvent inputEvent)
	{
		return inputEvent is InputEventScreenTouch { Pressed: true, Index: >= 1 };
	}
}

/// <summary>
/// Global touch ergonomics helper attached to NGame on iOS/mobile:
/// - Prevents sticky hover tips after finger-up (tapping elsewhere clears tips; long-press pins tip until next tap).
/// - Suppresses accidental tap activation after a long-press inspect gesture.
/// </summary>
public partial class IosTouchInputOverlay : Node
{
	private const double _longPressSeconds = 0.32;
	private const float _dragCancelPx = 22f;
	private const double _maxIosParticlePreprocessSeconds = 1.5;

	private SceneTree? _tree;
	private bool _primaryDown;
	private double _pressDuration;
	private Vector2 _pressStartPos;
	private bool _movedPastThreshold;
	private bool _longPressTriggered;
	private bool _tipPinnedByLongPress;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		if (IosMobileAdapter.IsIosRuntime)
		{
			_tree = GetTree();
			if (_tree != null)
			{
				_tree.NodeAdded += OnNodeAddedOnIos;
			}
		}
		Log.Info($"[IosTouchInputOverlay] Active (IsIos={IosMobileAdapter.IsIosRuntime}, SimulateIphone17={IosMobileAdapter.SimulateIphone17})");
	}

	public override void _ExitTree()
	{
		if (_tree != null)
		{
			_tree.NodeAdded -= OnNodeAddedOnIos;
			_tree = null;
		}
	}

	private static void OnNodeAddedOnIos(Node node)
	{
		// Godot 4.5 Metal enqueues preprocess/step compute dispatches into a single MTLCommandBuffer
		// on frame 1. Large preprocess values (100s-600s in main_menu_bg, Act 3 Glory, Neow, bosses)
		// allocate 1.3-2.6 GB of transient Metal command buffer RAM -> instant iOS Jetsam SIGKILL.
		if (node is GpuParticles2D gp2d && gp2d.Preprocess > _maxIosParticlePreprocessSeconds)
		{
			gp2d.Preprocess = _maxIosParticlePreprocessSeconds;
		}
		else if (node is GpuParticles3D gp3d && gp3d.Preprocess > _maxIosParticlePreprocessSeconds)
		{
			gp3d.Preprocess = _maxIosParticlePreprocessSeconds;
		}
	}

	public override void _Process(double delta)
	{
		if (!_primaryDown || _movedPastThreshold || _longPressTriggered)
		{
			return;
		}
		_pressDuration += delta;
		if (_pressDuration >= _longPressSeconds)
		{
			_longPressTriggered = true;
			_tipPinnedByLongPress = true;
		}
	}

	public override void _Input(InputEvent inputEvent)
	{
		if (!IosMobileAdapter.IsMobileTouch)
		{
			return;
		}
		if (inputEvent is InputEventScreenTouch touch)
		{
			if (touch.Index == 0)
			{
				if (touch.Pressed)
				{
					// If a hover tip was pinned from a previous long-press, clear it on the next tap.
					if (_tipPinnedByLongPress)
					{
						NHoverTipSet.Clear();
						_tipPinnedByLongPress = false;
					}
					_primaryDown = true;
					_pressDuration = 0.0;
					_pressStartPos = touch.Position;
					_movedPastThreshold = false;
					_longPressTriggered = false;
				}
				else
				{
					bool wasLongPress = _longPressTriggered;
					_primaryDown = false;
					if (!wasLongPress)
					{
						// Clear any transient hover tips triggered solely by a quick tap so they don't stick on touchscreens.
						Callable.From(NHoverTipSet.Clear).CallDeferred();
					}
					else
					{
						// Consume the release after a long-press so inspecting an item doesn't also click/activate it.
						GetViewport()?.SetInputAsHandled();
					}
				}
			}
		}
		else if (inputEvent is InputEventScreenDrag drag && drag.Index == 0 && _primaryDown)
		{
			if (drag.Position.DistanceTo(_pressStartPos) > _dragCancelPx)
			{
				_movedPastThreshold = true;
			}
		}
	}
}
