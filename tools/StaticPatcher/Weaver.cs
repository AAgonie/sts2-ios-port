using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StaticPatcher;

public static class Weaver
{
	private static readonly string[] ModNames = { "ClaudeFool", "P3CardArt", "P5CardArt", "P4Yu", "P3Makoto", "P5Joker" };

	private static readonly HashSet<string> GodotBaseTypes = new(StringComparer.Ordinal)
	{
		"Node", "Node2D", "Node3D", "Control", "CanvasItem", "CanvasLayer",
		"TextureRect", "ColorRect", "Sprite2D", "Label", "RichTextLabel", "Button",
		"Panel", "PanelContainer", "MarginContainer", "HBoxContainer", "VBoxContainer",
		"CenterContainer", "FlowContainer", "GridContainer", "ScrollContainer",
		"SubViewport", "Viewport", "Window", "AudioStreamPlayer", "AudioStreamPlayer2D",
		"GpuParticles2D", "CpuParticles2D", "Line2D", "Polygon2D", "Camera2D", "GodotObject",
		"Resource", "RefCounted", "ShaderMaterial", "VideoStreamPlayer"
	};

	public static int RunPrepareMods()
	{
		if (!File.Exists(Program.ReportPath))
		{
			Console.Error.WriteLine("resolved_patches.json not found. Run 'discover' first.");
			return 1;
		}
		var report = JsonSerializer.Deserialize<DiscoveryReport>(File.ReadAllText(Program.ReportPath))!;
		var patchClasses = new HashSet<string>(report.Patches.Select(p => p.PatchClassFullName), StringComparer.Ordinal);
		var patchMethodMap = report.Patches
			.GroupBy(p => p.PatchClassFullName)
			.ToDictionary(
				g => g.Key,
				g => new HashSet<string>(g.Select(x => x.PatchMethodName), StringComparer.Ordinal));

		string modsOutRoot = Path.Combine(Program.RecoveredDir, "src", "Mods");
		if (Directory.Exists(modsOutRoot))
		{
			Directory.Delete(modsOutRoot, recursive: true);
		}
		Directory.CreateDirectory(modsOutRoot);

		int copied = 0;
		int promotedClasses = 0;
		int addedPartial = 0;

		foreach (var modName in ModNames)
		{
			string srcDir = Path.Combine(Program.DecompModsDir, modName);
			string dstDir = Path.Combine(modsOutRoot, modName);
			foreach (var file in Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories))
			{
				string rel = Path.GetRelativePath(srcDir, file);
				if (rel.StartsWith("GodotPlugins.Game", StringComparison.OrdinalIgnoreCase) ||
				    rel.StartsWith("Properties", StringComparison.OrdinalIgnoreCase) ||
				    rel.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
				    rel.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				string code = File.ReadAllText(file, Encoding.UTF8);
				var tree = CSharpSyntaxTree.ParseText(code);
				var root = tree.GetCompilationUnitRoot();

				var rewriter = new ModSourceRewriter(patchClasses, patchMethodMap);
				var newRoot = (CompilationUnitSyntax)rewriter.Visit(root);
				promotedClasses += rewriter.PromotedClasses;
				addedPartial += rewriter.AddedPartial;

				string outPath = Path.Combine(dstDir, rel);
				Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
				File.WriteAllText(outPath, newRoot.ToFullString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				copied++;
			}
		}

		Console.WriteLine($"Prepared {copied} mod C# files into src/Mods/ (promoted {promotedClasses} patch classes, added partial to {addedPartial} Godot classes).");
		return 0;
	}

	private sealed class ModSourceRewriter : CSharpSyntaxRewriter
	{
		private readonly HashSet<string> _patchClasses;
		private readonly Dictionary<string, HashSet<string>> _patchMethodMap;
		private readonly Stack<string> _nsStack = new();
		private readonly Stack<string> _typeStack = new();
		public int PromotedClasses;
		public int AddedPartial;

		public ModSourceRewriter(HashSet<string> patchClasses, Dictionary<string, HashSet<string>> patchMethodMap)
		{
			_patchClasses = patchClasses;
			_patchMethodMap = patchMethodMap;
		}

		private string CurrentFullTypeName(string typeName)
		{
			var parts = new List<string>();
			foreach (var ns in _nsStack.Reverse()) parts.Add(ns);
			foreach (var t in _typeStack.Reverse()) parts.Add(t);
			parts.Add(typeName);
			return string.Join(".", parts);
		}

		public override SyntaxNode? VisitUsingDirective(UsingDirectiveSyntax node)
		{
			if (node.Name?.ToString() == "System.Reflection.Emit")
			{
				return null; // Strip Emit imports (only used in removed Transpilers)
			}
			return base.VisitUsingDirective(node);
		}

		public override SyntaxNode? VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node)
		{
			_nsStack.Push(node.Name.ToString());
			var res = base.VisitFileScopedNamespaceDeclaration(node);
			_nsStack.Pop();
			return res;
		}

		public override SyntaxNode? VisitNamespaceDeclaration(NamespaceDeclarationSyntax node)
		{
			_nsStack.Push(node.Name.ToString());
			var res = base.VisitNamespaceDeclaration(node);
			_nsStack.Pop();
			return res;
		}

		public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
		{
			string fullName = CurrentFullTypeName(node.Identifier.Text);
			bool isPatchClass = _patchClasses.Contains(fullName);

			_typeStack.Push(node.Identifier.Text);
			var visited = (ClassDeclarationSyntax)base.VisitClassDeclaration(node)!;
			_typeStack.Pop();

			var mods = visited.Modifiers;

			// Promote patch classes (and CharSelectBgPatch) to public so target classes in MegaCrit.Sts2.* can call them directly
			if (isPatchClass || fullName.EndsWith(".CharSelectBgPatch", StringComparison.Ordinal))
			{
				mods = MakePublic(mods);
				PromotedClasses++;
			}

			// Add partial to any Godot Node/Control subclass so Godot.SourceGenerators works cleanly
			if (visited.BaseList != null && !mods.Any(SyntaxKind.PartialKeyword))
			{
				foreach (var bt in visited.BaseList.Types)
				{
					string baseName = bt.Type.ToString();
					int dot = baseName.LastIndexOf('.');
					if (dot >= 0) baseName = baseName.Substring(dot + 1);
					if (GodotBaseTypes.Contains(baseName))
					{
						mods = mods.Add(SyntaxFactory.Token(SyntaxKind.PartialKeyword).WithTrailingTrivia(SyntaxFactory.Space));
						AddedPartial++;
						break;
					}
				}
			}

			return visited.WithModifiers(mods);
		}

		public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
		{
			// Remove Harmony Transpiler methods (handled statically via PortCharSelectBg)
			if (node.Identifier.Text == "Transpiler" &&
			    node.ReturnType.ToString().Contains("CodeInstruction", StringComparison.Ordinal))
			{
				return null;
			}

			string enclosingType = string.Join(".", _nsStack.Reverse().Concat(_typeStack.Reverse()));
			string mName = node.Identifier.Text;

			bool shouldPromote = false;
			if (_patchMethodMap.TryGetValue(enclosingType, out var mset) && mset.Contains(mName))
			{
				shouldPromote = true;
			}
			else if (enclosingType.EndsWith(".CharSelectBgPatch", StringComparison.Ordinal) && mName == "InstantiateBackground")
			{
				shouldPromote = true;
			}

			if (shouldPromote)
			{
				node = node.WithModifiers(MakePublic(node.Modifiers));
			}

			return base.VisitMethodDeclaration(node);
		}

		private static SyntaxTokenList MakePublic(SyntaxTokenList mods)
		{
			var kept = mods.Where(m =>
				!m.IsKind(SyntaxKind.PrivateKeyword) &&
				!m.IsKind(SyntaxKind.ProtectedKeyword) &&
				!m.IsKind(SyntaxKind.InternalKeyword) &&
				!m.IsKind(SyntaxKind.PublicKeyword)).ToList();

			SyntaxTriviaList leading = mods.Count > 0 ? mods[0].LeadingTrivia : SyntaxFactory.TriviaList();
			if (kept.Count > 0)
			{
				kept[0] = kept[0].WithLeadingTrivia(SyntaxFactory.TriviaList());
			}
			var pubTok = SyntaxFactory.Token(leading, SyntaxKind.PublicKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space));
			kept.Insert(0, pubTok);
			return SyntaxFactory.TokenList(kept);
		}
	}

	// =========================================================================
	// STAGE 3: WEAVE
	// =========================================================================
	public static int RunWeave()
	{
		if (!File.Exists(Program.ReportPath))
		{
			Console.Error.WriteLine("resolved_patches.json not found. Run 'discover' first.");
			return 1;
		}
		var report = JsonSerializer.Deserialize<DiscoveryReport>(File.ReadAllText(Program.ReportPath))!;

		// Filter out Transpilers (handled by PortCharSelectBg)
		var weaveEntries = report.Patches
			.Where(p => p.PatchKind != "Transpiler")
			.ToList();

		// Group by target type full name
		var byType = weaveEntries
			.GroupBy(p => p.TargetTypeFullName)
			.ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

		string srcRoot = Path.Combine(Program.RecoveredDir, "src");
		string modsRoot = Path.Combine(srcRoot, "Mods") + Path.DirectorySeparatorChar;

		// Build index: TypeFullName -> list of .cs files containing that type declaration
		var csFiles = Directory.GetFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
			.Where(f => !f.StartsWith(modsRoot, StringComparison.OrdinalIgnoreCase))
			.ToList();

		var matchedEntries = new HashSet<PatchEntry>();
		int filesModified = 0;
		int membersWoven = 0;

		foreach (var file in csFiles)
		{
			string text = File.ReadAllText(file, Encoding.UTF8);
			// Quick pre-filter: check if file mentions namespace/class name of any target type
			var tree = CSharpSyntaxTree.ParseText(text);
			var root = tree.GetCompilationUnitRoot();

			// Find if any type declared in this file is in byType
			var declaredTypes = CollectDeclaredTypes(root);
			if (!declaredTypes.Any(t => byType.ContainsKey(t)))
				continue;

			var targetRewriter = new TargetSourceWeaver(byType, matchedEntries);
			var newRoot = (CompilationUnitSyntax)targetRewriter.Visit(root);
			if (targetRewriter.WovenCount > 0)
			{
				File.WriteAllText(file, newRoot.ToFullString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				filesModified++;
				membersWoven += targetRewriter.WovenCount;
			}
		}

		var missed = weaveEntries.Where(e => !matchedEntries.Contains(e)).ToList();
		Console.WriteLine($"Woven {membersWoven} target members across {filesModified} files ({matchedEntries.Count}/{weaveEntries.Count} patch entries matched).");
		if (missed.Count > 0)
		{
			Console.Error.WriteLine($"MISSED {missed.Count} patch entries:");
			foreach (var m in missed)
			{
				Console.Error.WriteLine($"  MISS: [{m.ModName}] {m.PatchClassFullName}.{m.PatchMethodName} ({m.PatchKind}) -> {m.TargetTypeFullName}.{m.TargetMethodName} ({m.TargetKind}, params={m.TargetParams.Count})");
			}
			return 2;
		}
		return 0;
	}

	private static List<string> CollectDeclaredTypes(CompilationUnitSyntax root)
	{
		var res = new List<string>();
		void Walk(SyntaxNode node, string prefix)
		{
			foreach (var child in node.ChildNodes())
			{
				if (child is BaseNamespaceDeclarationSyntax ns)
				{
					string next = string.IsNullOrEmpty(prefix) ? ns.Name.ToString() : prefix + "." + ns.Name;
					Walk(ns, next);
				}
				else if (child is TypeDeclarationSyntax td)
				{
					string full = string.IsNullOrEmpty(prefix) ? td.Identifier.Text : prefix + "." + td.Identifier.Text;
					res.Add(full);
					Walk(td, full + "+");
				}
			}
		}
		Walk(root, "");
		return res;
	}

	private sealed class TargetSourceWeaver : CSharpSyntaxRewriter
	{
		private readonly Dictionary<string, List<PatchEntry>> _byType;
		private readonly HashSet<PatchEntry> _matched;
		private readonly Stack<string> _nsStack = new();
		private readonly Stack<string> _typeStack = new();
		public int WovenCount;

		public TargetSourceWeaver(Dictionary<string, List<PatchEntry>> byType, HashSet<PatchEntry> matched)
		{
			_byType = byType;
			_matched = matched;
		}

		private string CurrentTypeFullName()
		{
			string ns = string.Join(".", _nsStack.Reverse());
			string ty = string.Join("+", _typeStack.Reverse());
			return string.IsNullOrEmpty(ns) ? ty : ns + "." + ty;
		}

		public override SyntaxNode? VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node)
		{
			_nsStack.Push(node.Name.ToString());
			var res = base.VisitFileScopedNamespaceDeclaration(node);
			_nsStack.Pop();
			return res;
		}

		public override SyntaxNode? VisitNamespaceDeclaration(NamespaceDeclarationSyntax node)
		{
			_nsStack.Push(node.Name.ToString());
			var res = base.VisitNamespaceDeclaration(node);
			_nsStack.Pop();
			return res;
		}

		public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
		{
			_typeStack.Push(node.Identifier.Text);
			var res = base.VisitClassDeclaration(node);
			_typeStack.Pop();
			return res;
		}

		public override SyntaxNode? VisitStructDeclaration(StructDeclarationSyntax node)
		{
			_typeStack.Push(node.Identifier.Text);
			var res = base.VisitStructDeclaration(node);
			_typeStack.Pop();
			return res;
		}

		public override SyntaxNode? VisitPropertyDeclaration(PropertyDeclarationSyntax node)
		{
			string typeName = CurrentTypeFullName();
			if (!_byType.TryGetValue(typeName, out var list))
				return base.VisitPropertyDeclaration(node);

			string propName = node.Identifier.Text;
			var getterPatches = list.Where(p => p.TargetKind == "Getter" && p.TargetMethodName == propName).ToList();
			if (getterPatches.Count == 0)
				return base.VisitPropertyDeclaration(node);

			foreach (var p in getterPatches) _matched.Add(p);
			WovenCount++;

			string retTypeStr = node.Type.ToString();
			bool isStatic = node.Modifiers.Any(SyntaxKind.StaticKeyword);

			// Convert expression-bodied property `public T Prop => expr;` or getter `get => expr;` or `get { ... }`
			BlockSyntax origBody;
			if (node.ExpressionBody != null)
			{
				origBody = SyntaxFactory.Block(SyntaxFactory.ReturnStatement(SyntaxFactory.Token(SyntaxKind.ReturnKeyword).WithTrailingTrivia(SyntaxFactory.Space), node.ExpressionBody.Expression, SyntaxFactory.Token(SyntaxKind.SemicolonToken)));
				var newGetterBody = BuildWovenBody(
					origBody,
					retTypeStr,
					isAsync: false,
					isStatic: isStatic,
					targetParams: new List<(string Name, string Type)>(),
					patches: getterPatches,
					typeName: typeName,
					methodDisplayName: "get_" + propName);
				var getterDecl = SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration, newGetterBody);
				return node
					.WithExpressionBody(null)
					.WithSemicolonToken(default)
					.WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.SingletonList(getterDecl)));
			}
			else if (node.AccessorList != null)
			{
				var newAccessors = new List<AccessorDeclarationSyntax>();
				foreach (var acc in node.AccessorList.Accessors)
				{
					if (acc.IsKind(SyntaxKind.GetAccessorDeclaration))
					{
						if (acc.Body != null)
							origBody = acc.Body;
						else if (acc.ExpressionBody != null)
							origBody = SyntaxFactory.Block(SyntaxFactory.ReturnStatement(SyntaxFactory.Token(SyntaxKind.ReturnKeyword).WithTrailingTrivia(SyntaxFactory.Space), acc.ExpressionBody.Expression, SyntaxFactory.Token(SyntaxKind.SemicolonToken)));
						else
							origBody = SyntaxFactory.Block(); // auto-property (unlikely)

						var newGetterBody = BuildWovenBody(
							origBody,
							retTypeStr,
							isAsync: false,
							isStatic: isStatic,
							targetParams: new List<(string Name, string Type)>(),
							patches: getterPatches,
							typeName: typeName,
							methodDisplayName: "get_" + propName);
						newAccessors.Add(acc.WithExpressionBody(null).WithSemicolonToken(default).WithBody(newGetterBody));
					}
					else
					{
						newAccessors.Add(acc);
					}
				}
				return node.WithAccessorList(node.AccessorList.WithAccessors(SyntaxFactory.List(newAccessors)));
			}
			return node;
		}

		public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
		{
			string typeName = CurrentTypeFullName();
			if (!_byType.TryGetValue(typeName, out var list))
				return base.VisitMethodDeclaration(node);

			string methodName = node.Identifier.Text;
			var candidates = list.Where(p => p.TargetKind == "Method" && p.TargetMethodName == methodName).ToList();
			if (candidates.Count == 0)
				return base.VisitMethodDeclaration(node);

			// Match overload by parameter count + simple type names
			var nodeParams = node.ParameterList.Parameters;
			var matched = candidates.Where(p => ParametersMatch(nodeParams, p.TargetParams)).ToList();
			if (matched.Count == 0)
				return base.VisitMethodDeclaration(node);

			foreach (var p in matched) _matched.Add(p);
			WovenCount++;

			bool isAsync = node.Modifiers.Any(SyntaxKind.AsyncKeyword);
			bool isStatic = node.Modifiers.Any(SyntaxKind.StaticKeyword);
			string retTypeStr = node.ReturnType.ToString();

			BlockSyntax origBody;
			if (node.Body != null)
			{
				origBody = node.Body;
			}
			else if (node.ExpressionBody != null)
			{
				if (retTypeStr == "void")
					origBody = SyntaxFactory.Block(SyntaxFactory.ExpressionStatement(node.ExpressionBody.Expression));
				else
					origBody = SyntaxFactory.Block(SyntaxFactory.ReturnStatement(SyntaxFactory.Token(SyntaxKind.ReturnKeyword).WithTrailingTrivia(SyntaxFactory.Space), node.ExpressionBody.Expression, SyntaxFactory.Token(SyntaxKind.SemicolonToken)));
			}
			else
			{
				return node; // abstract/extern
			}

			var targetParamPairs = nodeParams.Select(p => (p.Identifier.Text, p.Type?.ToString() ?? "object")).ToList();

			// If outer method was `async`, remove `async` from outer signature and place it on inner local function __StsPatchOrig!
			// Exception: `async void` stays non-async outer calling `async void __StsPatchOrig()`.
			var newModifiers = isAsync
				? SyntaxFactory.TokenList(node.Modifiers.Where(m => !m.IsKind(SyntaxKind.AsyncKeyword)))
				: node.Modifiers;

			var newBody = BuildWovenBody(
				origBody,
				retTypeStr,
				isAsync: isAsync,
				isStatic: isStatic,
				targetParams: targetParamPairs,
				patches: matched,
				typeName: typeName,
				methodDisplayName: methodName);

			return node
				.WithModifiers(newModifiers)
				.WithExpressionBody(null)
				.WithSemicolonToken(default)
				.WithBody(newBody);
		}

		private static bool ParametersMatch(SeparatedSyntaxList<ParameterSyntax> syntaxParams, List<TargetParamInfo> targetParams)
		{
			if (syntaxParams.Count != targetParams.Count)
				return false;
			for (int i = 0; i < syntaxParams.Count; i++)
			{
				string st = NormalizeTypeName(syntaxParams[i].Type?.ToString() ?? "");
				string tt = NormalizeTypeName(targetParams[i].TypeFullName);
				if (!TypeNamesCompatible(st, tt))
					return false;
			}
			return true;
		}

		private static string NormalizeTypeName(string s)
		{
			s = s.Replace("global::", "").Replace("?", "").Replace(" ", "").Trim();
			s = Regex.Replace(s, @"(?:System\.)?Nullable<([^<>]+)>", "$1");
			// Map C# aliases to BCL simple names
			s = Regex.Replace(s, @"\bstring\b", "String");
			s = Regex.Replace(s, @"\bint\b", "Int32");
			s = Regex.Replace(s, @"\buint\b", "UInt32");
			s = Regex.Replace(s, @"\blong\b", "Int64");
			s = Regex.Replace(s, @"\bulong\b", "UInt64");
			s = Regex.Replace(s, @"\bshort\b", "Int16");
			s = Regex.Replace(s, @"\bushort\b", "UInt16");
			s = Regex.Replace(s, @"\bbyte\b", "Byte");
			s = Regex.Replace(s, @"\bsbyte\b", "SByte");
			s = Regex.Replace(s, @"\bfloat\b", "Single");
			s = Regex.Replace(s, @"\bdouble\b", "Double");
			s = Regex.Replace(s, @"\bdecimal\b", "Decimal");
			s = Regex.Replace(s, @"\bbool\b", "Boolean");
			s = Regex.Replace(s, @"\bobject\b", "Object");
			s = Regex.Replace(s, @"\bchar\b", "Char");
			return s;
		}

		private static string StripNamespaces(string s)
		{
			// Turn A.B.Foo<C.D.Bar> into Foo<Bar>
			return Regex.Replace(s, @"(?:[A-Za-z_][A-Za-z0-9_]*\.)+([A-Za-z_][A-Za-z0-9_]*)", "$1");
		}

		private static bool TypeNamesCompatible(string a, string b)
		{
			if (string.Equals(a, b, StringComparison.Ordinal)) return true;
			return string.Equals(StripNamespaces(a), StripNamespaces(b), StringComparison.Ordinal);
		}

		private static BlockSyntax BuildWovenBody(
			BlockSyntax origBody,
			string retTypeStr,
			bool isAsync,
			bool isStatic,
			List<(string Name, string Type)> targetParams,
			List<PatchEntry> patches,
			string typeName,
			string methodDisplayName)
		{
			bool isVoid = retTypeStr == "void";
			// Group patches by PatchClassFullName so Prefix/Postfix/Finalizer in the same class share __state!
			var prefixes = patches.Where(p => p.PatchKind == "Prefix").OrderByDescending(p => p.Priority).ToList();
			var postfixes = patches.Where(p => p.PatchKind == "Postfix").OrderBy(p => p.Priority).ToList();
			var finalizers = patches.Where(p => p.PatchKind == "Finalizer").OrderBy(p => p.Priority).ToList();

			// Assign unique state variable per patch class that uses __state
			var stateVars = new Dictionary<string, (string VarName, string TypeName)>(StringComparer.Ordinal);
			int stateIdx = 0;
			foreach (var p in patches)
			{
				var stParam = p.PatchParams.FirstOrDefault(x => x.Name == "__state");
				if (stParam != null && !stateVars.ContainsKey(p.PatchClassFullName))
				{
					stateVars[p.PatchClassFullName] = ($"__stsState_{stateIdx++}", ToGlobalType(stParam.TypeFullName));
				}
			}

			bool needsOrigMethod = patches.Any(p => p.PatchParams.Any(x => x.Name == "__originalMethod"));
			bool needsArgs = patches.Any(p => p.PatchParams.Any(x => x.Name == "__args"));
			bool hasFinalizers = finalizers.Count > 0;

			var sb = new StringBuilder();
			sb.AppendLine("{");
			sb.AppendLine("// <STSPATCH:BEGIN>");

			// Local function containing the original body (preserves `this`, `base`, private fields, `async`, `yield`, early `return`s!)
			string localRet = retTypeStr;
			string asyncKw = isAsync ? "async " : "";
			sb.AppendLine($"{asyncKw}{localRet} __StsPatchOrig()");
			sb.AppendLine(origBody.ToFullString().Trim());

			sb.AppendLine("bool __stsRunOrig = true;");
			if (!isVoid)
			{
				sb.AppendLine($"{retTypeStr} __stsResult = default!;");
			}
			foreach (var kv in stateVars)
			{
				sb.AppendLine($"{kv.Value.TypeName} {kv.Value.VarName} = default!;");
			}
			if (needsOrigMethod)
			{
				string paramTypesArr = targetParams.Count == 0
					? "global::System.Type.EmptyTypes"
					: "new global::System.Type[] { " + string.Join(", ", targetParams.Select(tp => $"typeof({tp.Type.TrimEnd('?')})")) + " }";
				sb.AppendLine($"global::System.Reflection.MethodBase __stsOrigMethod = typeof(global::{typeName.Replace('+', '.')}).GetMethod(\"{methodDisplayName}\", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.Static | global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.NonPublic, null, {paramTypesArr}, null) ?? global::System.Reflection.MethodBase.GetCurrentMethod()!;");
			}
			if (needsArgs)
			{
				sb.AppendLine($"object?[] __stsArgs = new object?[] {{ {string.Join(", ", targetParams.Select(tp => tp.Name))} }};");
			}

			if (hasFinalizers)
			{
				sb.AppendLine("global::System.Exception? __stsCaughtEx = null;");
				sb.AppendLine("try");
				sb.AppendLine("{");
			}

			// 1. Prefixes
			foreach (var p in prefixes)
			{
				string call = BuildPatchCall(p, isStatic, isVoid, targetParams, stateVars, "__stsCaughtEx", retTypeStr);
				if (p.PatchMethodReturnType == "System.Boolean")
				{
					sb.AppendLine($"if (__stsRunOrig && !{call}) {{ __stsRunOrig = false; }}");
				}
				else
				{
					sb.AppendLine($"if (__stsRunOrig) {{ {call}; }}");
				}
			}

			// Sync back any __args mutations? (Usually read-only in these mods; skip unsafe cast unless needed)

			// 2. Original body
			if (isVoid)
			{
				sb.AppendLine("if (__stsRunOrig) { __StsPatchOrig(); }");
			}
			else
			{
				sb.AppendLine("if (__stsRunOrig) { __stsResult = __StsPatchOrig(); }");
			}

			// 3. Postfixes
			foreach (var p in postfixes)
			{
				string call = BuildPatchCall(p, isStatic, isVoid, targetParams, stateVars, "__stsCaughtEx", retTypeStr);
				sb.AppendLine($"{call};");
			}

			if (hasFinalizers)
			{
				sb.AppendLine("}");
				sb.AppendLine("catch (global::System.Exception __stsEx)");
				sb.AppendLine("{");
				sb.AppendLine("__stsCaughtEx = __stsEx;");
				sb.AppendLine("}");
				foreach (var f in finalizers)
				{
					string call = BuildPatchCall(f, isStatic, isVoid, targetParams, stateVars, "__stsCaughtEx", retTypeStr);
					if (f.PatchMethodReturnType == "System.Exception")
					{
						sb.AppendLine($"__stsCaughtEx = {call};");
					}
					else
					{
						sb.AppendLine($"{call};");
					}
				}
				sb.AppendLine("if (__stsCaughtEx != null) { global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(__stsCaughtEx).Throw(); }");
			}

			if (!isVoid)
			{
				sb.AppendLine("return __stsResult;");
			}
			sb.AppendLine("// <STSPATCH:END>");
			sb.AppendLine("}");

			var parsed = SyntaxFactory.ParseStatement(sb.ToString()) as BlockSyntax;
			if (parsed == null)
			{
				throw new InvalidOperationException($"Failed to parse generated block for {typeName}.{methodDisplayName}:\n{sb}");
			}
			return parsed;
		}

		private static string BuildPatchCall(
			PatchEntry p,
			bool targetIsStatic,
			bool targetIsVoid,
			List<(string Name, string Type)> targetParams,
			Dictionary<string, (string VarName, string TypeName)> stateVars,
			string exVarName,
			string targetRetTypeStr)
		{
			var args = new List<string>();
			foreach (var pp in p.PatchParams)
			{
				string refMod = pp.IsOut ? "out " : (pp.IsRef ? "ref " : (pp.IsIn ? "in " : ""));
				string ppType = ToGlobalType(pp.TypeFullName);

				if (pp.Name == "__instance")
				{
					if (targetIsStatic)
						args.Add("null!");
					else if (pp.TypeFullName == "System.Object")
						args.Add("this");
					else
						args.Add($"({ppType})(object)this");
				}
				else if (pp.Name == "__result")
				{
					if (targetIsVoid)
					{
						args.Add("default!");
					}
					else if (pp.IsRef || pp.IsOut)
					{
						args.Add($"{refMod}__stsResult");
					}
					else if (pp.TypeFullName == "System.Object")
					{
						args.Add("__stsResult");
					}
					else
					{
						args.Add($"({ppType})(object)__stsResult");
					}
				}
				else if (pp.Name == "__state")
				{
					var sv = stateVars[p.PatchClassFullName];
					if (pp.IsRef || pp.IsOut)
						args.Add($"{refMod}{sv.VarName}");
					else
						args.Add(sv.VarName);
				}
				else if (pp.Name == "__originalMethod")
				{
					args.Add("__stsOrigMethod");
				}
				else if (pp.Name == "__args")
				{
					args.Add("__stsArgs");
				}
				else if (pp.Name == "__runOriginal")
				{
					args.Add("__stsRunOrig");
				}
				else if (pp.Name == "__exception")
				{
					args.Add(exVarName);
				}
				else if (pp.Name.StartsWith("___", StringComparison.Ordinal))
				{
					string fieldName = pp.Name.Substring(3);
					if (pp.IsRef || pp.IsOut)
						args.Add($"{refMod}this.{fieldName}");
					else
						args.Add($"this.{fieldName}");
				}
				else if (pp.HarmonyArgumentIndex.HasValue && pp.HarmonyArgumentIndex.Value < targetParams.Count)
				{
					var tp = targetParams[pp.HarmonyArgumentIndex.Value];
					args.Add(FormatParamArg(tp.Name, pp, ppType, refMod));
				}
				else if (Regex.IsMatch(pp.Name, @"^__(\d+)$"))
				{
					int idx = int.Parse(pp.Name.Substring(2));
					var tp = targetParams[idx];
					args.Add(FormatParamArg(tp.Name, pp, ppType, refMod));
				}
				else
				{
					// Match by parameter name (exact or case-insensitive)
					string lookupName = pp.HarmonyArgumentName ?? pp.Name;
					int idx = targetParams.FindIndex(t => string.Equals(t.Name, lookupName, StringComparison.Ordinal));
					if (idx < 0)
						idx = targetParams.FindIndex(t => string.Equals(t.Name, lookupName, StringComparison.OrdinalIgnoreCase));
					if (idx < 0)
					{
						// Fallback: match by unique compatible type
						var byT = targetParams.Select((t, i) => (t, i))
							.Where(x => TypeNamesCompatible(NormalizeTypeName(x.t.Type), NormalizeTypeName(pp.TypeFullName)))
							.ToList();
						if (byT.Count == 1) idx = byT[0].i;
					}
					if (idx < 0)
						throw new InvalidOperationException($"Cannot bind patch param '{pp.Name}' ({pp.TypeFullName}) on {p.PatchClassFullName}.{p.PatchMethodName} -> {p.TargetTypeFullName}.{p.TargetMethodName}({string.Join(", ", targetParams.Select(x => x.Type + " " + x.Name))})");
					args.Add(FormatParamArg(targetParams[idx].Name, pp, ppType, refMod));
				}
			}

			return $"global::{p.PatchClassFullName}.{p.PatchMethodName}({string.Join(", ", args)})";
		}

		private static string FormatParamArg(string targetParamName, PatchParamInfo pp, string ppType, string refMod)
		{
			if (pp.IsRef || pp.IsOut)
				return $"{refMod}{targetParamName}";
			if (pp.TypeFullName == "System.Object")
				return targetParamName;
			return $"({ppType})(object){targetParamName}!";
		}

		private static string ToGlobalType(string typeFullName)
		{
			if (typeFullName == "void") return "void";
			if (typeFullName.EndsWith("[]")) return ToGlobalType(typeFullName.Substring(0, typeFullName.Length - 2)) + "[]";
			int lt = typeFullName.IndexOf('<');
			if (lt >= 0)
			{
				string outer = "global::" + typeFullName.Substring(0, lt);
				string inner = typeFullName.Substring(lt + 1, typeFullName.Length - lt - 2);
				var parts = SplitGenericArgs(inner).Select(a => ToGlobalType(a.Trim()));
				return $"{outer}<{string.Join(", ", parts)}>";
			}
			return "global::" + typeFullName;
		}

		private static List<string> SplitGenericArgs(string inner)
		{
			var res = new List<string>();
			int depth = 0;
			int start = 0;
			for (int i = 0; i < inner.Length; i++)
			{
				if (inner[i] == '<') depth++;
				else if (inner[i] == '>') depth--;
				else if (inner[i] == ',' && depth == 0)
				{
					res.Add(inner.Substring(start, i - start));
					start = i + 1;
				}
			}
			res.Add(inner.Substring(start));
			return res;
		}
	}
}
