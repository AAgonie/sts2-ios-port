using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Rooms;

namespace HarmonyLib;

public enum MethodType
{
	Normal,
	Getter,
	Setter,
	Constructor,
	StaticConstructor,
	Enumerator,
	Async
}

public static class Priority
{
	public const int Last = 0;
	public const int VeryLow = 100;
	public const int Low = 200;
	public const int LowerThanNormal = 300;
	public const int Normal = 400;
	public const int HigherThanNormal = 500;
	public const int High = 600;
	public const int VeryHigh = 700;
	public const int First = 800;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = true)]
public class HarmonyPatch : Attribute
{
	public HarmonyPatch() { }
	public HarmonyPatch(Type declaringType) { }
	public HarmonyPatch(Type declaringType, Type[] argumentTypes) { }
	public HarmonyPatch(Type declaringType, string methodName) { }
	public HarmonyPatch(Type declaringType, string methodName, params Type[] argumentTypes) { }
	public HarmonyPatch(Type declaringType, string methodName, MethodType methodType) { }
	public HarmonyPatch(Type declaringType, MethodType methodType) { }
	public HarmonyPatch(Type declaringType, MethodType methodType, params Type[] argumentTypes) { }
	public HarmonyPatch(string methodName) { }
	public HarmonyPatch(string methodName, params Type[] argumentTypes) { }
	public HarmonyPatch(string methodName, MethodType methodType) { }
	public HarmonyPatch(MethodType methodType) { }
	public HarmonyPatch(MethodType methodType, params Type[] argumentTypes) { }
	public HarmonyPatch(Type[] argumentTypes) { }
}

[AttributeUsage(AttributeTargets.Method)]
public class HarmonyPrefix : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
public class HarmonyPostfix : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
public class HarmonyFinalizer : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
public class HarmonyTranspiler : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
public class HarmonyPrepare : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
public class HarmonyTargetMethod : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
public class HarmonyTargetMethods : Attribute { }

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class HarmonyPriority : Attribute
{
	public int Priority { get; }
	public HarmonyPriority(int priority) { Priority = priority; }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class HarmonyAfter : Attribute
{
	public HarmonyAfter(params string[] after) { }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class HarmonyBefore : Attribute
{
	public HarmonyBefore(params string[] before) { }
}

[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public class HarmonyArgument : Attribute
{
	public HarmonyArgument(string originalName) { }
	public HarmonyArgument(int index) { }
	public HarmonyArgument(int index, string name) { }
	public HarmonyArgument(string originalName, string newName) { }
}

public class HarmonyMethod
{
	public MethodInfo? method;
	public int priority = -1;
	public string[]? before;
	public string[]? after;

	public HarmonyMethod() { }
	public HarmonyMethod(MethodInfo? method) { this.method = method; }
	public HarmonyMethod(Type methodType, string methodName, Type[]? parameters = null)
	{
		method = AccessTools.Method(methodType, methodName, parameters);
	}
	public HarmonyMethod(Delegate @delegate) { method = @delegate.Method; }
}

public class PatchClassProcessor
{
	private readonly Type _type;

	public PatchClassProcessor(Type type)
	{
		_type = type;
	}

	/// <summary>
	/// All patches are statically woven at compile time; return a non-empty list for classes that check Patch().Count &gt; 0.
	/// </summary>
	public List<MethodInfo> Patch()
	{
		var list = new List<MethodInfo>();
		var m = _type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly).FirstOrDefault();
		if (m != null)
		{
			list.Add(m);
		}
		return list;
	}
}

/// <summary>
/// Compile-time/static no-op Harmony shim for iOS NativeAOT (zero Emit / zero MonoMod).
/// All patches are woven directly into game source files at build time by StaticPatcher.
/// </summary>
public class Harmony
{
	public string Id { get; }

	public Harmony(string id)
	{
		Id = id;
	}

	public void PatchAll() { }
	public void PatchAll(Assembly assembly) { }
	public PatchClassProcessor CreateClassProcessor(Type type) => new PatchClassProcessor(type);

	public MethodInfo? Patch(
		MethodBase? original,
		HarmonyMethod? prefix = null,
		HarmonyMethod? postfix = null,
		HarmonyMethod? transpiler = null,
		HarmonyMethod? finalizer = null) => original as MethodInfo;

	public void UnpatchAll(string? harmonyID = null) { }

	public static bool HasAnyPatches(string harmonyID) => false;

	public static IEnumerable<MethodBase> GetAllPatchedMethods() => Array.Empty<MethodBase>();
}

public static class AccessTools
{
	public delegate ref F FieldRef<in T, F>(T instance);

	public const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.GetField | BindingFlags.SetField | BindingFlags.GetProperty | BindingFlags.SetProperty;
	public const BindingFlags allDeclared = all | BindingFlags.DeclaredOnly;

	public static Type? TypeByName(string name)
	{
		Type? t = typeof(AccessTools).Assembly.GetType(name, throwOnError: false);
		if (t != null) return t;
		t = Type.GetType(name, throwOnError: false);
		if (t != null) return t;
		foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
		{
			t = asm.GetType(name, throwOnError: false);
			if (t != null) return t;
		}
		return null;
	}

	public static Type[] GetTypesFromAssembly(Assembly assembly)
	{
		try
		{
			return assembly.GetTypes();
		}
		catch (ReflectionTypeLoadException ex)
		{
			return ex.Types.Where(t => t != null).ToArray()!;
		}
	}

	public static FieldInfo? Field(Type? type, string name)
	{
		for (Type? cur = type; cur != null; cur = cur.BaseType)
		{
			FieldInfo? f = cur.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (f != null) return f;
		}
		return null;
	}

	public static PropertyInfo? Property(Type? type, string name)
	{
		for (Type? cur = type; cur != null; cur = cur.BaseType)
		{
			PropertyInfo? p = cur.GetProperty(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (p != null) return p;
		}
		return null;
	}

	public static MethodInfo? PropertyGetter(Type? type, string name) => Property(type, name)?.GetGetMethod(nonPublic: true);

	public static MethodInfo? PropertySetter(Type? type, string name) => Property(type, name)?.GetSetMethod(nonPublic: true);

	public static MethodInfo? DeclaredMethod(Type? type, string name, Type[]? parameters = null, Type[]? generics = null)
	{
		if (type == null) return null;
		const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		MethodInfo? m = parameters != null
			? type.GetMethod(name, flags, null, parameters, null)
			: type.GetMethods(flags).FirstOrDefault(x => x.Name == name);
		return m;
	}

	public static MethodInfo? Method(Type? type, string name, Type[]? parameters = null, Type[]? generics = null)
	{
		for (Type? cur = type; cur != null; cur = cur.BaseType)
		{
			MethodInfo? m = DeclaredMethod(cur, name, parameters, generics);
			if (m != null) return m;
		}
		return null;
	}

	public static MethodInfo? Method(string typeColonMethodname, Type[]? parameters = null, Type[]? generics = null)
	{
		if (string.IsNullOrEmpty(typeColonMethodname)) return null;
		int idx = typeColonMethodname.IndexOf(':');
		if (idx <= 0 || idx >= typeColonMethodname.Length - 1) return null;
		string typeName = typeColonMethodname.Substring(0, idx);
		string methodName = typeColonMethodname.Substring(idx + 1);
		return Method(TypeByName(typeName), methodName, parameters, generics);
	}

	public static TDelegate MethodDelegate<TDelegate>(MethodInfo? method, object? instance = null, bool virtualCall = true) where TDelegate : Delegate
	{
		if (method == null) throw new ArgumentNullException(nameof(method));
		return instance != null
			? (TDelegate)Delegate.CreateDelegate(typeof(TDelegate), instance, method)
			: (TDelegate)Delegate.CreateDelegate(typeof(TDelegate), method);
	}

	// =========================================================================
	// 100% NativeAOT zero-Emit FieldRefAccess via .NET 9 [UnsafeAccessor]
	// =========================================================================
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hoverTip")]
	private static extern ref NHoverTipSet? Get_NSovereignBladeVfx_hoverTip(NSovereignBladeVfx instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_cards")]
	private static extern ref List<CardModel> Get_NCardGrid_cards(NCardGrid instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_visuals")]
	private static extern ref ICombatRoomVisuals Get_NCombatRoom_visuals(NCombatRoom instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_isTerminal")]
	private static extern ref bool Get_NRewardsScreen_isTerminal(NRewardsScreen instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_bgContainer")]
	private static extern ref Control Get_NCharacterSelectScreen_bgContainer(NCharacterSelectScreen instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_beforeDamage")]
	private static extern ref Func<System.Threading.Tasks.Task>? Get_AttackCommand_beforeDamage(AttackCommand instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_tween")]
	private static extern ref Tween? Get_NTransition_tween(NTransition instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_bgContainer")]
	private static extern ref Control Get_NMultiplayerLoadGameScreen_bgContainer(NMultiplayerLoadGameScreen instance);

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_icon")]
	private static extern ref TextureRect Get_NCharacterSelectButton_icon(NCharacterSelectButton instance);

	public static FieldRef<T, F> FieldRefAccess<T, F>(string fieldName) where T : class
	{
		if (typeof(T) == typeof(NSovereignBladeVfx) && fieldName == "_hoverTip")
			return (FieldRef<T, F>)(object)(FieldRef<NSovereignBladeVfx, NHoverTipSet?>)Get_NSovereignBladeVfx_hoverTip;
		if (typeof(T) == typeof(NCardGrid) && fieldName == "_cards")
			return (FieldRef<T, F>)(object)(FieldRef<NCardGrid, List<CardModel>>)Get_NCardGrid_cards;
		if (typeof(T) == typeof(NCombatRoom) && fieldName == "_visuals")
			return (FieldRef<T, F>)(object)(FieldRef<NCombatRoom, ICombatRoomVisuals>)Get_NCombatRoom_visuals;
		if (typeof(T) == typeof(NRewardsScreen) && fieldName == "_isTerminal")
			return (FieldRef<T, F>)(object)(FieldRef<NRewardsScreen, bool>)Get_NRewardsScreen_isTerminal;
		if (typeof(T) == typeof(NCharacterSelectScreen) && fieldName == "_bgContainer")
			return (FieldRef<T, F>)(object)(FieldRef<NCharacterSelectScreen, Control>)Get_NCharacterSelectScreen_bgContainer;
		if (typeof(T) == typeof(AttackCommand) && fieldName == "_beforeDamage")
			return (FieldRef<T, F>)(object)(FieldRef<AttackCommand, Func<System.Threading.Tasks.Task>?>)Get_AttackCommand_beforeDamage;
		if (typeof(T) == typeof(NTransition) && fieldName == "_tween")
			return (FieldRef<T, F>)(object)(FieldRef<NTransition, Tween?>)Get_NTransition_tween;
		if (typeof(T) == typeof(NMultiplayerLoadGameScreen) && fieldName == "_bgContainer")
			return (FieldRef<T, F>)(object)(FieldRef<NMultiplayerLoadGameScreen, Control>)Get_NMultiplayerLoadGameScreen_bgContainer;
		if (typeof(T) == typeof(NCharacterSelectButton) && fieldName == "_icon")
			return (FieldRef<T, F>)(object)(FieldRef<NCharacterSelectButton, TextureRect>)Get_NCharacterSelectButton_icon;

		throw new NotSupportedException($"[HarmonyCompat/AOT] Unregistered FieldRefAccess<{typeof(T).Name}, {typeof(F).Name}>(\"{fieldName}\")");
	}
}

/// <summary>
/// Lightweight AOT-compatible reflection helper matching HarmonyLib.Traverse.
/// </summary>
public sealed class Traverse
{
	private readonly Type? _type;
	private readonly object? _root;
	private readonly MemberInfo? _info;
	private readonly MethodBase? _method;
	private readonly object?[]? _params;

	private Traverse(Type? type, object? root, MemberInfo? info = null, MethodBase? method = null, object?[]? parameters = null)
	{
		_type = type;
		_root = root;
		_info = info;
		_method = method;
		_params = parameters;
	}

	public static Traverse Create(object? root) => new Traverse(root?.GetType(), root);
	public static Traverse Create(Type type) => new Traverse(type, null);
	public static Traverse Create<T>() => new Traverse(typeof(T), null);

	public Traverse Field(string name)
	{
		if (string.IsNullOrEmpty(name)) return new Traverse(null, null);
		object? target = _info != null ? GetValue() : _root;
		Type? t = target?.GetType() ?? _type;
		FieldInfo? fi = AccessTools.Field(t, name);
		return new Traverse(fi?.FieldType, target, fi);
	}

	public Traverse Property(string name, object?[]? index = null)
	{
		if (string.IsNullOrEmpty(name)) return new Traverse(null, null);
		object? target = _info != null ? GetValue() : _root;
		Type? t = target?.GetType() ?? _type;
		PropertyInfo? pi = AccessTools.Property(t, name);
		return new Traverse(pi?.PropertyType, target, pi, null, index);
	}

	public Traverse Method(string name, params object?[] arguments)
	{
		if (string.IsNullOrEmpty(name)) return new Traverse(null, null);
		object? target = _info != null ? GetValue() : _root;
		Type? t = target?.GetType() ?? _type;
		Type[] argTypes = arguments.Select(a => a?.GetType() ?? typeof(object)).ToArray();
		MethodInfo? mi = AccessTools.Method(t, name, argTypes) ?? AccessTools.Method(t, name);
		return new Traverse(mi?.ReturnType, target, null, mi, arguments);
	}

	public Traverse Method(string name, Type[] paramTypes, object?[]? arguments = null)
	{
		object? target = _info != null ? GetValue() : _root;
		Type? t = target?.GetType() ?? _type;
		MethodInfo? mi = AccessTools.Method(t, name, paramTypes);
		return new Traverse(mi?.ReturnType, target, null, mi, arguments);
	}

	public bool FieldExists() => _info is FieldInfo;
	public bool PropertyExists() => _info is PropertyInfo;
	public bool MethodExists() => _method != null;

	public object? GetValue()
	{
		if (_info is FieldInfo fi)
			return fi.IsStatic ? fi.GetValue(null) : (_root != null ? fi.GetValue(_root) : null);
		if (_info is PropertyInfo pi)
			return pi.GetValue(_root, _params);
		if (_method != null)
			return _method.Invoke(_root, _params);
		return _root;
	}

	public object? GetValue(params object?[] arguments)
	{
		if (_method != null)
			return _method.Invoke(_root, arguments);
		return GetValue();
	}

	public T? GetValue<T>()
	{
		object? v = GetValue();
		return v is T typed ? typed : default;
	}

	public T? GetValue<T>(params object?[] arguments)
	{
		object? v = GetValue(arguments);
		return v is T typed ? typed : default;
	}

	public Traverse SetValue(object? value)
	{
		if (_info is FieldInfo fi)
		{
			if (fi.IsStatic) fi.SetValue(null, value);
			else if (_root != null) fi.SetValue(_root, value);
		}
		else if (_info is PropertyInfo pi && pi.CanWrite)
		{
			pi.SetValue(_root, value, _params);
		}
		return this;
	}
}
