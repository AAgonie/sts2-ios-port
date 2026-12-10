using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization;
using HarmonyLib;

namespace StaticPatcher;

public sealed class PatchEntry
{
	public string ModName { get; set; } = "";
	public string PatchClassFullName { get; set; } = "";
	public string PatchKind { get; set; } = ""; // Prefix, Postfix, Finalizer, Transpiler
	public string PatchMethodName { get; set; } = "";
	public string PatchMethodReturnType { get; set; } = "";
	public int Priority { get; set; } = 400;
	public List<PatchParamInfo> PatchParams { get; set; } = new();

	public string TargetAssembly { get; set; } = "";
	public string TargetTypeFullName { get; set; } = "";
	public string TargetMethodName { get; set; } = "";
	public string TargetKind { get; set; } = "Method"; // Method, Getter, Setter, Constructor
	public bool TargetIsStatic { get; set; }
	public string TargetReturnType { get; set; } = "";
	public List<TargetParamInfo> TargetParams { get; set; } = new();
}

public sealed class PatchParamInfo
{
	public string Name { get; set; } = "";
	public string TypeFullName { get; set; } = "";
	public bool IsRef { get; set; }
	public bool IsOut { get; set; }
	public bool IsIn { get; set; }
	public int? HarmonyArgumentIndex { get; set; }
	public string? HarmonyArgumentName { get; set; }
}

public sealed class TargetParamInfo
{
	public string Name { get; set; } = "";
	public string TypeFullName { get; set; } = "";
	public bool IsRef { get; set; }
	public bool IsOut { get; set; }
	public bool IsIn { get; set; }
}

public sealed class DiscoveryReport
{
	public List<PatchEntry> Patches { get; set; } = new();
	public List<string> Warnings { get; set; } = new();
	public List<string> Errors { get; set; } = new();
}

sealed class ModLoadContext : AssemblyLoadContext
{
	private readonly List<string> _searchDirs;

	public ModLoadContext(IEnumerable<string> searchDirs) : base(isCollectible: false)
	{
		_searchDirs = searchDirs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	protected override Assembly? Load(AssemblyName assemblyName)
	{
		if (assemblyName.Name == "0Harmony")
		{
			return typeof(Harmony).Assembly;
		}
		foreach (var dir in _searchDirs)
		{
			string candidate = Path.Combine(dir, assemblyName.Name + ".dll");
			if (File.Exists(candidate))
			{
				return LoadFromAssemblyPath(candidate);
			}
		}
		return null;
	}
}

public static partial class Program
{
	public static int Main(string[] args)
	{
		if (args.Length == 0 || args[0] == "discover")
		{
			return RunDiscover();
		}
		if (args[0] == "prepare-mods")
		{
			return RunPrepareMods();
		}
		if (args[0] == "weave")
		{
			return RunWeave();
		}
		if (args[0] == "all")
		{
			int rc = RunDiscover();
			if (rc != 0) return rc;
			rc = RunPrepareMods();
			if (rc != 0) return rc;
			return RunWeave();
		}
		Console.Error.WriteLine("Usage: StaticPatcher [discover|prepare-mods|weave|all]");
		return 1;
	}

	public static readonly string WorkspaceRoot = @"c:\Users\12049\Documents\anti-gravity\Slay ios";
	public static readonly string RecoveredDir = Path.Combine(WorkspaceRoot, "recovered");
	public static readonly string DecompModsDir = Path.Combine(WorkspaceRoot, "decomp", "mods");
	public static readonly string GameDir = @"C:\Personal Program Files of agonie\Steam\steamapps\common\Slay the Spire 2";
	public static readonly string GameDataDir = Path.Combine(GameDir, "data_sts2_windows_x86_64");
	public static readonly string ReportPath = Path.Combine(WorkspaceRoot, "docs", "resolved_patches.json");

	static int RunDiscover()
	{
		string binDir = Path.Combine(RecoveredDir, ".godot", "mono", "temp", "bin", "Debug");
		string modsDir = Path.Combine(GameDir, "mods");
		string workshopDir = @"C:\Personal Program Files of agonie\Steam\steamapps\workshop\content\2868840";

		var modDlls = new (string Name, string DllPath)[]
		{
			("P3CardArt", Path.Combine(modsDir, @"P3CardArt-1.0.3-universal\P3CardArt\P3CardArt.dll")),
			("P5CardArt", Path.Combine(modsDir, @"P5CardArt-1.0.2-universal\P5CardArt\P5CardArt.dll")),
			("P4Yu", Path.Combine(modsDir, @"P4Yu_0.9.46\P4Yu\P4Yu.dll")),
			("P3Makoto", Path.Combine(modsDir, @"P3Makoto-0.15.48-universal\P3Makoto\P3Makoto.dll")),
			("P5Joker", Path.Combine(modsDir, @"P5Joker-0.9.90-universal\P5Joker\P5Joker.dll")),
		};

		var searchDirs = new List<string> { binDir, GameDataDir };
		searchDirs.AddRange(modDlls.Select(m => Path.GetDirectoryName(m.DllPath)!));
		string? claudeDll = Directory.GetFiles(workshopDir, "ClaudeFool.dll", SearchOption.AllDirectories).FirstOrDefault();
		if (claudeDll != null) searchDirs.Add(Path.GetDirectoryName(claudeDll)!);

		var alc = new ModLoadContext(searchDirs);
		Assembly sts2Asm = alc.LoadFromAssemblyPath(Path.Combine(binDir, "sts2.dll"));
		Console.WriteLine($"Loaded sts2.dll from {sts2Asm.Location} ({sts2Asm.GetTypes().Length} types)");

		var report = new DiscoveryReport();

		foreach (var (modName, dllPath) in modDlls)
		{
			Assembly modAsm = alc.LoadFromAssemblyPath(dllPath);
			int classCount = 0;
			int entryCount = 0;
			foreach (var type in modAsm.GetTypes())
			{
				if (type.GetCustomAttributes(typeof(HarmonyPatch), true).Length == 0)
					continue;
				classCount++;
				try
				{
					var targets = ResolveTargets(type, report);
					if (targets.Count == 0)
					{
						report.Warnings.Add($"[{modName}] {type.FullName}: 0 targets resolved (skipped)");
						continue;
					}
					var patchMethods = FindPatchMethods(type);
					if (patchMethods.Count == 0)
					{
						report.Warnings.Add($"[{modName}] {type.FullName}: no Prefix/Postfix/Finalizer/Transpiler found");
						continue;
					}
					foreach (var target in targets)
					{
						foreach (var (kind, pm) in patchMethods)
						{
							var entry = BuildPatchEntry(modName, type, kind, pm, target);
							report.Patches.Add(entry);
							entryCount++;
						}
					}
				}
				catch (Exception ex)
				{
					report.Errors.Add($"[{modName}] {type.FullName}: {ex.GetType().Name}: {ex.Message}");
				}
			}
			Console.WriteLine($"[{modName}] {classCount} patch classes -> {entryCount} patch entries");
		}

		// Add ClaudeFool manual Harmony patches
		if (claudeDll != null)
		{
			Assembly claudeAsm = alc.LoadFromAssemblyPath(claudeDll);
			int added = DiscoverClaudeFoolManualPatches(sts2Asm, claudeAsm, report);
			Console.WriteLine($"[ClaudeFool] manual patches -> {added} patch entries");
		}
		else
		{
			report.Errors.Add("ClaudeFool.dll not found in workshop dir!");
		}

		var jsonOpts = new JsonSerializerOptions { WriteIndented = true };
		File.WriteAllText(ReportPath, JsonSerializer.Serialize(report, jsonOpts));

		Console.WriteLine($"Total patches: {report.Patches.Count}, Warnings: {report.Warnings.Count}, Errors: {report.Errors.Count}");
		Console.WriteLine($"Distinct target methods: {report.Patches.Select(p => $"{p.TargetTypeFullName}.{p.TargetMethodName}({string.Join(",", p.TargetParams.Select(x => x.TypeFullName))})").Distinct().Count()}");
		var nonSts2 = report.Patches.Where(p => p.TargetAssembly != "sts2").ToList();
		Console.WriteLine($"Non-sts2 targets: {nonSts2.Count}");
		foreach (var p in nonSts2)
			Console.WriteLine($"  NON-STS2: [{p.ModName}] {p.PatchClassFullName}.{p.PatchMethodName} -> [{p.TargetAssembly}] {p.TargetTypeFullName}.{p.TargetMethodName}");
		foreach (var w in report.Warnings) Console.WriteLine($"  WARN: {w}");
		foreach (var e in report.Errors) Console.WriteLine($"  ERR:  {e}");

		return report.Errors.Count > 0 ? 2 : 0;
	}

	static int DiscoverClaudeFoolManualPatches(Assembly sts2Asm, Assembly claudeAsm, DiscoveryReport report)
	{
		int count = 0;
		const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

		void Add(string patchTypeName, string kind, string patchMethodName, MethodBase? target, int priority = 400)
		{
			if (target == null)
			{
				report.Warnings.Add($"[ClaudeFool] Target null for {patchTypeName}.{patchMethodName}");
				return;
			}
			var pt = claudeAsm.GetType(patchTypeName);
			var pm = pt?.GetMethod(patchMethodName, Any);
			if (pt == null || pm == null)
			{
				report.Errors.Add($"[ClaudeFool] Could not find patch method {patchTypeName}.{patchMethodName}");
				return;
			}
			var entry = BuildPatchEntry("ClaudeFool", pt, kind, pm, target);
			entry.Priority = priority;
			report.Patches.Add(entry);
			count++;
		}

		Type? T(string fullName) => sts2Asm.GetType(fullName);
		MethodInfo? M(string typeName, string methodName, Type[]? paramTypes = null)
		{
			var t = T(typeName);
			if (t == null) return null;
			return paramTypes != null
				? t.GetMethod(methodName, Any, null, paramTypes, null)
				: t.GetMethods(Any | BindingFlags.DeclaredOnly).FirstOrDefault(m => m.Name == methodName)
				  ?? t.GetMethod(methodName, Any);
		}

		// 1. Coop.cs: NCreature._Ready -> Postfix Coop.After
		Add("ClaudeFool.Coop", "Postfix", "After", M("MegaCrit.Sts2.Core.Nodes.Combat.NCreature", "_Ready"));

		// 2. Kill.cs
		Add("ClaudeFool.Kill", "Prefix", "Before", M("MegaCrit.Sts2.Core.Hooks.Hook", "BeforeAttack"));
		Add("ClaudeFool.Kill", "Postfix", "After", M("MegaCrit.Sts2.Core.Hooks.Hook", "BeforeAttack"));
		Add("ClaudeFool.Kill", "Postfix", "Hits", M("MegaCrit.Sts2.Core.Hooks.Hook", "ModifyAttackHitCount"));
		foreach (var m in T("MegaCrit.Sts2.Core.Combat.CombatManager")!.GetMethods(Any | BindingFlags.DeclaredOnly).Where(x => x.Name == "EndCombatInternal"))
			Add("ClaudeFool.Kill", "Prefix", "Won", m);
		Add("ClaudeFool.Kill", "Prefix", "Proceed", M("MegaCrit.Sts2.Core.Nodes.Screens.NRewardsScreen", "OnProceedButtonPressed"));
		Add("ClaudeFool.Kill", "Prefix", "PlayBegins", M("MegaCrit.Sts2.Core.Models.CardModel", "OnPlayWrapper"));
		Add("ClaudeFool.Kill", "Postfix", "PlayEnds", M("MegaCrit.Sts2.Core.Models.CardModel", "OnPlayWrapper"));
		foreach (var m in T("MegaCrit.Sts2.Core.Nodes.Audio.NAudioManager")!.GetMethods(Any | BindingFlags.DeclaredOnly).Where(x => x.Name == "PlayOneShot" && x.GetParameters().Length == 3))
			Add("ClaudeFool.Kill", "Prefix", "Quiet", m);
		foreach (var m in T("MegaCrit.Sts2.Core.Audio.Debug.NDebugAudioManager")!.GetMethods(Any | BindingFlags.DeclaredOnly).Where(x => x.Name == "Play" && x.ReturnType == typeof(int) && x.GetParameters().Length >= 1 && x.GetParameters()[0].ParameterType == typeof(string)))
			Add("ClaudeFool.Kill", "Prefix", "Stream", m);
		Add("ClaudeFool.Kill", "Prefix", "Track", M("MegaCrit.Sts2.Core.Nodes.Audio.NRunMusicController", "UpdateTrack", Type.EmptyTypes));

		// 3. Melody.cs: NFoolCombatUi._Ready (let's verify exact method name!)
		var melodySrc = File.ReadAllText(Path.Combine(DecompModsDir, "ClaudeFool", "ClaudeFool", "Melody.cs"));
		var mMatch = System.Text.RegularExpressions.Regex.Match(melodySrc, @"AccessTools\.Method\(type,\s*""([^""]+)""");
		if (mMatch.Success)
			Add("ClaudeFool.Melody", "Postfix", "After", M("MegaCrit.Sts2.Core.Nodes.Combat.NFoolCombatUi", mMatch.Groups[1].Value));

		// 4. State.cs: 12 Hook.* Postfix Dirty + Hook.AfterDamageGiven Prefix Given
		string[] stateHooks =
		{
			"AfterPowerAmountChanged", "AfterCardChangedPiles", "BeforeCardPlayed", "AfterCardPlayed",
			"AfterCardDrawn", "AfterCardDiscarded", "AfterCardExhausted", "AfterCardGeneratedForCombat",
			"AfterPlayerTurnStart", "BeforeCombatStart", "AfterCombatEnd", "AfterSideTurnStart"
		};
		foreach (var sh in stateHooks)
			Add("ClaudeFool.State", "Postfix", "Dirty", M("MegaCrit.Sts2.Core.Hooks.Hook", sh));
		Add("ClaudeFool.State", "Prefix", "Given", M("MegaCrit.Sts2.Core.Hooks.Hook", "AfterDamageGiven"));

		// 5. Tarot.cs: CardModel.get_Portrait -> Postfix PortraitAfter; NCard.UpdatePortrait / Reload -> Postfix RefreshAfter
		Add("ClaudeFool.Tarot", "Postfix", "PortraitAfter", T("MegaCrit.Sts2.Core.Models.CardModel")?.GetProperty("Portrait", Any)?.GetGetMethod(true));
		var ncardType = T("MegaCrit.Sts2.Core.Nodes.Cards.NCard");
		foreach (var nm in new[] { "UpdatePortrait", "Reload" })
		{
			var mm = ncardType?.GetMethod(nm, Any, null, Type.EmptyTypes, null);
			if (mm != null) { Add("ClaudeFool.Tarot", "Postfix", "RefreshAfter", mm); break; }
		}

		// 6. Text.cs: LocManager.TriggerLocaleChange -> Prefix BeforeTrigger
		Add("ClaudeFool.Text", "Prefix", "BeforeTrigger", M("MegaCrit.Sts2.Core.Localization.LocManager", "TriggerLocaleChange"));

		return count;
	}

	static List<MethodBase> ResolveTargets(Type patchType, DiscoveryReport report)
	{
		const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		var results = new List<MethodBase>();

		// Check TargetMethods()
		var targetMethodsFn = patchType.GetMethods(Any).FirstOrDefault(m =>
			m.Name == "TargetMethods" || m.GetCustomAttribute<HarmonyTargetMethods>() != null);
		if (targetMethodsFn != null)
		{
			var res = targetMethodsFn.Invoke(null, null) as IEnumerable<MethodBase>;
			if (res != null)
				results.AddRange(res.Where(x => x != null));
			return results;
		}

		// Check TargetMethod()
		var targetMethodFn = patchType.GetMethods(Any).FirstOrDefault(m =>
			m.Name == "TargetMethod" || m.GetCustomAttribute<HarmonyTargetMethod>() != null);
		if (targetMethodFn != null)
		{
			var res = targetMethodFn.Invoke(null, null) as MethodBase;
			if (res != null)
				results.Add(res);
			return results;
		}

		// Parse [HarmonyPatch] attributes
		var merged = HarmonyMethodExtensions.GetMergedFromType(patchType);
		if (merged.declaringType == null)
		{
			return results;
		}

		MethodType mt = merged.methodType ?? MethodType.Normal;
		MethodBase? found = null;
		switch (mt)
		{
			case MethodType.Normal:
				found = merged.argumentTypes != null
					? AccessTools.DeclaredMethod(merged.declaringType, merged.methodName, merged.argumentTypes)
					  ?? AccessTools.Method(merged.declaringType, merged.methodName, merged.argumentTypes)
					: AccessTools.DeclaredMethod(merged.declaringType, merged.methodName)
					  ?? AccessTools.Method(merged.declaringType, merged.methodName);
				break;
			case MethodType.Getter:
				found = AccessTools.PropertyGetter(merged.declaringType, merged.methodName);
				break;
			case MethodType.Setter:
				found = AccessTools.PropertySetter(merged.declaringType, merged.methodName);
				break;
			case MethodType.Constructor:
				found = AccessTools.DeclaredConstructor(merged.declaringType, merged.argumentTypes)
					?? AccessTools.Constructor(merged.declaringType, merged.argumentTypes);
				break;
		}
		if (found != null)
		{
			results.Add(found);
		}
		return results;
	}

	static List<(string Kind, MethodInfo Method)> FindPatchMethods(Type patchType)
	{
		const BindingFlags Any = BindingFlags.DeclaredOnly | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		var list = new List<(string, MethodInfo)>();
		foreach (var m in patchType.GetMethods(Any))
		{
			if (m.Name == "Prefix" || m.GetCustomAttribute<HarmonyPrefix>() != null)
				list.Add(("Prefix", m));
			else if (m.Name == "Postfix" || m.GetCustomAttribute<HarmonyPostfix>() != null)
				list.Add(("Postfix", m));
			else if (m.Name == "Finalizer" || m.GetCustomAttribute<HarmonyFinalizer>() != null)
				list.Add(("Finalizer", m));
			else if (m.Name == "Transpiler" || m.GetCustomAttribute<HarmonyTranspiler>() != null)
				list.Add(("Transpiler", m));
		}
		return list;
	}

	static PatchEntry BuildPatchEntry(string modName, Type patchType, string kind, MethodInfo pm, MethodBase target)
	{
		var prioAttr = pm.GetCustomAttribute<HarmonyPriority>() ?? patchType.GetCustomAttribute<HarmonyPriority>();
		int prio = prioAttr?.info.priority ?? 400;

		string targetKind = "Method";
		string targetMethodName = target.Name;
		if (target is ConstructorInfo)
		{
			targetKind = "Constructor";
		}
		else if (target.IsSpecialName && target.Name.StartsWith("get_"))
		{
			targetKind = "Getter";
			targetMethodName = target.Name.Substring(4);
		}
		else if (target.IsSpecialName && target.Name.StartsWith("set_"))
		{
			targetKind = "Setter";
			targetMethodName = target.Name.Substring(4);
		}

		string targetRet = target is MethodInfo tmi ? FormatType(tmi.ReturnType) : "void";

		var entry = new PatchEntry
		{
			ModName = modName,
			PatchClassFullName = patchType.FullName!.Replace('+', '.'),
			PatchKind = kind,
			PatchMethodName = pm.Name,
			PatchMethodReturnType = FormatType(pm.ReturnType),
			Priority = prio,
			TargetAssembly = target.DeclaringType!.Assembly.GetName().Name ?? "",
			TargetTypeFullName = target.DeclaringType!.FullName!,
			TargetMethodName = targetMethodName,
			TargetKind = targetKind,
			TargetIsStatic = target.IsStatic,
			TargetReturnType = targetRet,
		};

		foreach (var p in pm.GetParameters())
		{
			var argAttr = p.GetCustomAttribute<HarmonyArgument>();
			Type pt = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
			entry.PatchParams.Add(new PatchParamInfo
			{
				Name = p.Name ?? "",
				TypeFullName = FormatType(pt),
				IsRef = p.ParameterType.IsByRef && !p.IsOut && !p.IsIn,
				IsOut = p.IsOut,
				IsIn = p.IsIn,
				HarmonyArgumentIndex = argAttr?.Index >= 0 ? argAttr.Index : null,
				HarmonyArgumentName = argAttr?.OriginalName
			});
		}

		foreach (var p in target.GetParameters())
		{
			Type pt = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
			entry.TargetParams.Add(new TargetParamInfo
			{
				Name = p.Name ?? "",
				TypeFullName = FormatType(pt),
				IsRef = p.ParameterType.IsByRef && !p.IsOut && !p.IsIn,
				IsOut = p.IsOut,
				IsIn = p.IsIn
			});
		}

		return entry;
	}

	public static string FormatType(Type t)
	{
		if (t == typeof(void)) return "void";
		if (t.IsByRef) return FormatType(t.GetElementType()!);
		if (t.IsArray) return FormatType(t.GetElementType()!) + "[" + new string(',', t.GetArrayRank() - 1) + "]";
		if (t.IsGenericType)
		{
			string baseName = (t.FullName ?? t.Name);
			int tick = baseName.IndexOf('`');
			if (tick >= 0) baseName = baseName.Substring(0, tick);
			baseName = baseName.Replace('+', '.');
			return $"{baseName}<{string.Join(", ", t.GetGenericArguments().Select(FormatType))}>";
		}
		return (t.FullName ?? t.Name).Replace('+', '.');
	}

	static int RunPrepareMods() => Weaver.RunPrepareMods();
	static int RunWeave() => Weaver.RunWeave();
}
