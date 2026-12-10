using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;
namespace ContraDevSync
{
    public static class LauncherPatch
    {
        public static void Patch(string input, string modulePath, string output)
        {
            if (File.Exists(output)) throw new IOException("The output launcher already exists.");
            var resolver = new DefaultAssemblyResolver(); resolver.AddSearchDirectory(Path.GetDirectoryName(modulePath));
            using (var assembly = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = resolver }))
            using (var module = AssemblyDefinition.ReadAssembly(modulePath))
            {
                if (assembly.Name.Name != "Contra_Launcher" || assembly.Name.HasPublicKey) throw new IOException("The new launcher build requires a separate compatibility check.");
                var main = assembly.EntryPoint;
                if (main == null || main.Name != "Main" || !main.HasBody) throw new IOException("The launcher entry point is not supported.");
                ValidateBranchTargets(assembly);
                bool previousIntegration = assembly.MainModule.Resources.Any(r => r.Name == "ContraDevSync.Patched.v1");
                bool integratedUi = assembly.MainModule.Resources.Any(r => r.Name == "ContraDevSync.IntegratedUi.v2");
                if (previousIntegration)
                {
                    if (main.Body.Instructions.Count(i => IsCall(i, "ContraDevSync.Bootstrap", "RunOrExit")) != 1 || main.Body.Instructions.Count(i => IsCall(i, "ContraDevSync.Bootstrap", "DecorateMainForm")) != 1)
                        throw new IOException("Dropbox contains an incompatible, previously modified launcher.");
                    if (integratedUi) {
                        if (!AllTypes(assembly.MainModule.Types).SelectMany(t => t.Methods).Where(m => m.HasBody).Any(m => m.Body.Instructions.Any(i => IsCall(i, "ContraDevSync.Bootstrap", "AwaitInitialUpdate"))))
                            throw new IOException("Invalid integrated updater hooks.");
                        if (assembly.MainModule.Resources.Any(r => r.Name == "ContraDevSync.Channels.v1")) { File.Copy(input, output); return; }
                    }
                }
                var render = main.Body.Instructions.Where(i => i.Operand is MethodReference && ((MethodReference)i.Operand).FullName == "System.Void System.Windows.Forms.Application::SetCompatibleTextRenderingDefault(System.Boolean)").ToList();
                var forms = main.Body.Instructions.Where(i => i.OpCode == OpCodes.Newobj && i.Operand is MethodReference && ((MethodReference)i.Operand).DeclaringType.FullName == "Contra.MainForm").ToList();
                var updates = AllTypes(assembly.MainModule.Types).SelectMany(t => t.Methods).Where(m => m.Name == "GetLauncherUpdate" && m.ReturnType.FullName == "System.Threading.Tasks.Task" && m.HasBody).ToList();
                if (render.Count != 1 || forms.Count != 1 || updates.Count != 1) throw new IOException("The new launcher structure has changed. The current version has been kept; the integration module needs to be adapted.");
                var form = assembly.MainModule.GetType("Contra.MainForm");
                var updateLogic = form.Methods.Single(m => m.Name == "UpdateLogic" && m.ReturnType.FullName == "System.Threading.Tasks.Task");
                var exit = form.Methods.Single(m => m.Name == "OnApplicationExit");
                var shown = form.Methods.Single(m => m.Name == "Form1_Shown");
                var stateAttribute = shown.CustomAttributes.Single(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.AsyncStateMachineAttribute");
                var stateType = ((TypeReference)stateAttribute.ConstructorArguments[0].Value).Resolve();
                var moveNext = stateType.Methods.Single(m => m.Name == "MoveNext");
                var owner = stateType.Fields.Single(f => f.FieldType.FullName == "Contra.MainForm");
                var finish = moveNext.Body.Instructions.Single(i => IsCall(i, "System.Runtime.CompilerServices.AsyncVoidMethodBuilder", "SetResult"));
                var before = AllTypes(assembly.MainModule.Types).SelectMany(t => t.Methods).Where(m => m.HasBody).ToDictionary(m => m.FullName, Signature);
                var resources = assembly.MainModule.Resources.OfType<EmbeddedResource>().ToDictionary(r => r.Name, r => Hashing.Bytes(r.GetResourceData()));
                var bootstrap = module.MainModule.GetType("ContraDevSync.Bootstrap");
                if (bootstrap == null) throw new IOException("The launcher integration module was not found.");
                Func<string, MethodReference> import = name => assembly.MainModule.ImportReference(bootstrap.Methods.Single(m => m.Name == name));
                var update = updates[0];
                if (!previousIntegration) {
                    var il = main.Body.GetILProcessor();
                    il.InsertAfter(render[0], Instruction.Create(OpCodes.Call, import("RunOrExit")));
                    var dup = Instruction.Create(OpCodes.Dup); il.InsertAfter(forms[0], dup); il.InsertAfter(dup, Instruction.Create(OpCodes.Call, import("DecorateMainForm")));
                    var first = update.Body.Instructions[0]; var updateIl = update.Body.GetILProcessor();
                    updateIl.InsertBefore(first, Instruction.Create(OpCodes.Call, import("IsEnabled")));
                    updateIl.InsertBefore(first, Instruction.Create(OpCodes.Brfalse, first));
                    updateIl.InsertBefore(first, Instruction.Create(OpCodes.Call, import("CompletedTask")));
                    updateIl.InsertBefore(first, Instruction.Create(OpCodes.Ret));
                    assembly.MainModule.Resources.Add(new EmbeddedResource("ContraDevSync.Patched.v1", ManifestResourceAttributes.Private, Encoding.UTF8.GetBytes("Source SHA256=" + Hashing.File(input, CancellationToken.None))));
                }
                if (!integratedUi) {
                var gateIl = updateLogic.Body.GetILProcessor(); var gateFirst = updateLogic.Body.Instructions[0];
                gateIl.InsertBefore(gateFirst, Instruction.Create(OpCodes.Call, import("IsEnabled")));
                gateIl.InsertBefore(gateFirst, Instruction.Create(OpCodes.Brfalse, gateFirst));
                gateIl.InsertBefore(gateFirst, Instruction.Create(OpCodes.Ldarg_0));
                gateIl.InsertBefore(gateFirst, Instruction.Create(OpCodes.Call, import("AwaitInitialUpdate")));
                gateIl.InsertBefore(gateFirst, Instruction.Create(OpCodes.Ret));
                var exitIl = exit.Body.GetILProcessor(); var exitFirst = exit.Body.Instructions[0];
                exitIl.InsertBefore(exitFirst, Instruction.Create(OpCodes.Call, import("SkipLauncherCleanup")));
                exitIl.InsertBefore(exitFirst, Instruction.Create(OpCodes.Brfalse, exitFirst));
                exitIl.InsertBefore(exitFirst, Instruction.Create(OpCodes.Ret));
                var finishIl = moveNext.Body.GetILProcessor();
                finishIl.InsertBefore(finish, Instruction.Create(OpCodes.Ldarg_0));
                finishIl.InsertBefore(finish, Instruction.Create(OpCodes.Ldfld, owner));
                finishIl.InsertBefore(finish, Instruction.Create(OpCodes.Call, import("NativeStartupFinished")));
                assembly.MainModule.Resources.Add(new EmbeddedResource("ContraDevSync.IntegratedUi.v2", ManifestResourceAttributes.Private, Encoding.UTF8.GetBytes("Integrated progress and startup gate")));
                }
                var launch = form.Methods.Single(m => m.Name == "LaunchBtn_Click");
                var launchIl = launch.Body.GetILProcessor(); var launchFirst = launch.Body.Instructions[0];
                launchIl.InsertBefore(launchFirst, Instruction.Create(OpCodes.Ldarg_0));
                launchIl.InsertBefore(launchFirst, Instruction.Create(OpCodes.Call, import("BeforeLaunch")));
                launchIl.InsertBefore(launchFirst, Instruction.Create(OpCodes.Brtrue, launchFirst));
                launchIl.InsertBefore(launchFirst, Instruction.Create(OpCodes.Ret));
                var arguments = form.Methods.Single(m => m.Name == "BuildGeneralsArguments");
                var argIl = arguments.Body.GetILProcessor();
                foreach (var ret in arguments.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList()) {
                    ret.OpCode = OpCodes.Call; ret.Operand = import("GameArguments"); argIl.InsertAfter(ret, Instruction.Create(OpCodes.Ret));
                }
                assembly.MainModule.Resources.Add(new EmbeddedResource("ContraDevSync.Channels.v1", ManifestResourceAttributes.Private, Encoding.UTF8.GetBytes("Dev / Merser version selection")));
                // Cecil preserves short branch opcodes. Injecting even eleven bytes can
                // push leave.s beyond +127 and silently wrap its signed byte operand.
                foreach (var method in new[] { main, update, updateLogic, exit, moveNext, launch, arguments }) ExpandShortBranches(method);
                assembly.Write(output);
                using (var check = AssemblyDefinition.ReadAssembly(output))
                {
                    ValidateBranchTargets(check);
                    var after = AllTypes(check.MainModule.Types).SelectMany(t => t.Methods).Where(m => m.HasBody).ToDictionary(m => m.FullName, Signature);
                    var changed = before.Keys.Where(k => before[k] != after[k]).ToList();
                    var expectedChanges = new[] { launch.FullName, arguments.FullName }.Concat(integratedUi ? new string[0] : new[] { updateLogic.FullName, exit.FullName, moveNext.FullName }).Concat(previousIntegration ? new string[0] : new[] { main.FullName, update.FullName }).OrderBy(x => x);
                    if (!changed.OrderBy(x => x).SequenceEqual(expectedChanges)) throw new IOException("Unexpected launcher modifications were detected.");
                    var afterResources = check.MainModule.Resources.OfType<EmbeddedResource>().ToDictionary(r => r.Name, r => Hashing.Bytes(r.GetResourceData()));
                    foreach (var pair in resources) if (!afterResources.ContainsKey(pair.Key) || afterResources[pair.Key] != pair.Value) throw new IOException("The launcher resources do not match.");
                    if (check.Name.FullName != assembly.Name.FullName || check.MainModule.Architecture != assembly.MainModule.Architecture) throw new IOException("The launcher assembly properties have changed.");
                }
            }
        }
        static void ExpandShortBranches(MethodDefinition method)
        {
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.OpCode.OperandType != OperandType.ShortInlineBrTarget) continue;
                string name = instruction.OpCode.Code.ToString();
                var field = typeof(OpCodes).GetField(name.Substring(0, name.Length - 2));
                if (field == null) throw new IOException("Unsupported short branch: " + name);
                instruction.OpCode = (OpCode)field.GetValue(null);
            }
        }
        static void ValidateBranchTargets(AssemblyDefinition assembly)
        {
            foreach (var method in AllTypes(assembly.MainModule.Types).SelectMany(t => t.Methods).Where(m => m.HasBody))
            {
                var instructions = method.Body.Instructions;
                foreach (var instruction in instructions)
                {
                    var kind = instruction.OpCode.OperandType;
                    if (kind == OperandType.InlineBrTarget || kind == OperandType.ShortInlineBrTarget)
                    {
                        var target = instruction.Operand as Instruction;
                        if (target == null || !instructions.Contains(target))
                            throw new IOException("The launcher contains an invalid jump in " + method.FullName + ". Use the original unmodified launcher or the corrected installer.");
                    }
                    else if (kind == OperandType.InlineSwitch)
                    {
                        var targets = instruction.Operand as Instruction[];
                        if (targets == null || targets.Any(t => t == null || !instructions.Contains(t)))
                            throw new IOException("The launcher contains an invalid switch in " + method.FullName + ".");
                    }
                }
            }
        }
        static bool IsCall(Instruction i, string type, string name) { var m = i.Operand as MethodReference; return m != null && m.DeclaringType.FullName == type && m.Name == name; }
        static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> types) { foreach (var t in types) { yield return t; foreach (var child in AllTypes(t.NestedTypes)) yield return child; } }
        static string Signature(MethodDefinition m)
        {
            return string.Join("\n", m.Body.Instructions.Select(i => i.OpCode.Name + " " + Operand(m, i.Operand))) + "\nEH:" + string.Join(";", m.Body.ExceptionHandlers.Select(e => e.HandlerType + ":" + m.Body.Instructions.IndexOf(e.TryStart) + ":" + m.Body.Instructions.IndexOf(e.TryEnd) + ":" + m.Body.Instructions.IndexOf(e.HandlerStart) + ":" + m.Body.Instructions.IndexOf(e.HandlerEnd)));
        }
        static string Operand(MethodDefinition m, object v) { if (v == null) return ""; if (v is Instruction) return "#" + m.Body.Instructions.IndexOf((Instruction)v); if (v is Instruction[]) return string.Join(",", ((Instruction[])v).Select(x => m.Body.Instructions.IndexOf(x))); return v.ToString(); }
    }
}
