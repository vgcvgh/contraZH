using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
class PreviewBuilder
{
    static void Main(string[] args)
    {
        using (var asm = AssemblyDefinition.ReadAssembly(args[0])) {
            var type = asm.MainModule.GetType("Contra.MainForm");
            var ctor = type.Methods.Single(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 0);
            var baseCall = (MethodReference)ctor.Body.Instructions.First(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference && ((MethodReference)i.Operand).Name == ".ctor").Operand;
            ctor.Body = new MethodBody(ctor); var il = ctor.Body.GetILProcessor();
            il.Append(Instruction.Create(OpCodes.Ldarg_0)); il.Append(Instruction.Create(OpCodes.Call, baseCall));
            il.Append(Instruction.Create(OpCodes.Ldarg_0)); il.Append(Instruction.Create(OpCodes.Call, type.Methods.Single(m => m.Name == "InitializeComponent"))); il.Append(Instruction.Create(OpCodes.Ret));
            foreach (var m in type.Methods.Where(m => m.Name == ".cctor" || m.Name == "Form1_Load" || m.Name == "Form1_Shown" || m.Name == "Form1_FormClosed")) {
                m.Body = new MethodBody(m); m.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
            }
            // This output is an inert visual fixture, never a distributable launcher.
            asm.Write(args[1]);
        }
    }
}
