using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class Patch
{
    static void Main(string[] args)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(System.IO.Path.GetDirectoryName(args[0]));
        var game = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });
        var vr = ModuleDefinition.ReadModule(args[1]).GetType("FrameVR");
        var boot = game.GetType("GameManager").Methods.Single(m => m.Name == "Awake").Body;
        var il = boot.GetILProcessor();
        il.InsertBefore(boot.Instructions.First(), il.Create(OpCodes.Call,
            game.ImportReference(vr.Methods.Single(m => m.Name == "Boot"))));
        var read = game.GetType("GameInput").Methods.Single(m => m.Name == "GetInput").Body;
        var end = read.Instructions.Last();
        if (end.Offset != 0x31d || end.OpCode != OpCodes.Ret)
            throw new System.InvalidOperationException("GameInput changed");
        end.OpCode = OpCodes.Ldarg_0;
        il = read.GetILProcessor();
        il.Emit(OpCodes.Call, game.ImportReference(vr.Methods.Single(m => m.Name == "Controls")));
        il.Emit(OpCodes.Ret);

        var player = game.GetType("JetPlayer").Methods.Single(m => m.Name == "Update").Body;
        il = player.GetILProcessor();
        il.InsertBefore(player.Instructions.First(), il.Create(OpCodes.Call,
            game.ImportReference(vr.Methods.Single(m => m.Name == "AimPlayer"))));

        foreach (var type in game.Types)
        foreach (var method in type.Methods.Where(m => m.HasBody))
        foreach (var op in method.Body.Instructions)
        {
            var call = op.Operand as MethodReference;
            if (call == null) continue;
            if (call.DeclaringType.FullName == "cInput" && call.Name == "GetKeyDown" &&
                call.Parameters.Count == 1 && call.Parameters[0].ParameterType.FullName == "System.String")
                op.Operand = game.ImportReference(vr.Methods.Single(m => m.Name == "ActionDown"));
            if (call.DeclaringType.FullName != "UnityEngine.Input") continue;
            var replacement = vr.Methods.SingleOrDefault(m => m.Name == call.Name &&
                m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(
                    call.Parameters.Select(p => p.ParameterType.FullName)));
            if (replacement != null) op.Operand = game.ImportReference(replacement);
        }
        game.Write(args[2]);
    }
}
