using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Relics;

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

	public static bool IsIosRuntime => OS.HasFeature("ios");

	public static bool IsMobileTouch => IsIosRuntime || OS.HasFeature("mobile") || DisplayServer.IsTouchscreenAvailable() || SimulateIphone17;

	/// <summary>
	/// Returns Dynamic Island / Home Indicator / rounded corner insets mapped to logical viewport coordinates.
	/// </summary>
	public static SafeInsets GetLogicalSafeInsets(Viewport? viewport)
	{
		if (viewport == null)
		{
			return default;
		}
		if (SimulateIphone17 && !IsIosRuntime)
		{
			// Simulated iPhone 17 landscape (2622x1206 @ 3x): ~59pt Dynamic Island left, ~18pt corner right, ~21pt home bar bottom
			return new SafeInsets(Left: 135f, Top: 0f, Right: 44f, Bottom: 48f);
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
		return new SafeInsets(left, top, right, bottom);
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
		if (topBar.LeftContainer != null && GodotObject.IsInstanceValid(topBar.LeftContainer))
		{
			var b = GetOrRecordBase(topBar.LeftContainer);
			topBar.LeftContainer.OffsetLeft = b.Left + insets.Left * 0.85f;
		}
		if (topBar.RightContainer != null && GodotObject.IsInstanceValid(topBar.RightContainer))
		{
			var b = GetOrRecordBase(topBar.RightContainer);
			topBar.RightContainer.OffsetRight = b.Right - insets.Right * 0.85f;
		}
	}

	public static void ApplyRelicInventorySafeArea(NRelicInventory relicInventory)
	{
		if (!IsMobileTouch || !GodotObject.IsInstanceValid(relicInventory))
		{
			return;
		}
		SafeInsets insets = GetLogicalSafeInsets(relicInventory.GetViewport());
		var b = GetOrRecordBase(relicInventory);
		relicInventory.OffsetLeft = b.Left + insets.Left * 0.85f;
		relicInventory.OffsetRight = b.Right - insets.Right * 0.85f;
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
		float leftPad = insets.Left * 0.8f;
		float rightPad = insets.Right * 0.8f;
		float bottomPad = insets.Bottom * 0.6f;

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
			combatUi.Hand.OffsetTop = b.Top - insets.Bottom * 0.45f;
			combatUi.Hand.OffsetBottom = b.Bottom - insets.Bottom * 0.45f;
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

	private bool _primaryDown;
	private double _pressDuration;
	private Vector2 _pressStartPos;
	private bool _movedPastThreshold;
	private bool _longPressTriggered;
	private bool _tipPinnedByLongPress;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		Log.Info($"[IosTouchInputOverlay] Active (IsIos={IosMobileAdapter.IsIosRuntime}, SimulateIphone17={IosMobileAdapter.SimulateIphone17})");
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
