using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class Patch
{
    // LateUpdate calls DoHealthFade for every piece on every frame. Only
    // channel changes and initialisation replace the underlying base colour.
    internal static void CacheHealthFade(ModuleDefinition game)
    {
        var type=game.GetType("TitanMaterialInfo");
        var flags=FieldAttributes.Private | FieldAttributes.NotSerialized;
        var valid=new FieldDefinition("vrFadeValid",flags,game.TypeSystem.Boolean);
        var last=new FieldDefinition("vrLastFade",flags,game.TypeSystem.Single);
        type.Fields.Add(valid);
        type.Fields.Add(last);
        foreach(string name in new[]{"Awake","UpdateChannelSettings"})
        {
            var reset=type.Methods.Single(m => m.Name==name).Body;
            var first=reset.Instructions.First();
            var edit=reset.GetILProcessor();
            edit.InsertBefore(first,edit.Create(OpCodes.Ldarg_0));
            edit.InsertBefore(first,edit.Create(OpCodes.Ldc_I4_0));
            edit.InsertBefore(first,edit.Create(OpCodes.Stfld,valid));
        }
        var body=type.Methods.Single(m => m.Name=="DoHealthFade").Body;
        var il=body.GetILProcessor();
        var start=body.Instructions.First();
        var changed=il.Create(OpCodes.Ldarg_0);
        foreach(var op in new[]{
            il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Ldfld,valid),
            il.Create(OpCodes.Brfalse,changed),
            il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Ldfld,last),
            il.Create(OpCodes.Ldarg_1),il.Create(OpCodes.Bne_Un,changed),
            il.Create(OpCodes.Ret),
            changed,il.Create(OpCodes.Ldarg_1),il.Create(OpCodes.Stfld,last),
            il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Ldc_I4_1),il.Create(OpCodes.Stfld,valid)
        }) il.InsertBefore(start,op);
    }

    internal static void PatchShots(ModuleDefinition game,TypeDefinition vr)
    {
        // Suppress only the dark spawn sprite. The original coroutine still
        // owns the particle lifetime, warning, sky transition and white flash.
        var spawn=game.GetType("TitanSpawner").NestedTypes.Single(t=>
            t.Name.StartsWith("<DoSpawnCoroutine>")).Methods.Single(m=>m.Name=="MoveNext").Body;
        var store=spawn.Instructions.Single(i=>i.OpCode==OpCodes.Stfld &&
            ((FieldReference)i.Operand).Name.StartsWith("<voidPart>"));
        var edit=spawn.GetILProcessor();
        edit.InsertBefore(store,edit.Create(OpCodes.Dup));
        edit.InsertBefore(store,edit.Create(OpCodes.Call,
            game.ImportReference(vr.Methods.Single(m=>m.Name=="SpawnEffect"))));

        var update=game.GetType("JetPlayer").Methods.Single(m=>m.Name=="Update").Body;
        // Only the Phoenix ray and the ordinary projectile spawn. Leave
        // camera-relative spread, audio positions and damage rules alone.
        // Match the original members, since inserting AimPlayer shifts
        // byte offsets when upgrading an already patched Steam copy.
        var code=update.Instructions;
        var phoenix=code.First(i=>i.OpCode==OpCodes.Callvirt &&
            ((MethodReference)i.Operand).FullName.Contains("UnityEngine.Camera::ViewportToWorldPoint("));
        var tip=code.Single(i=>i.OpCode==OpCodes.Ldfld &&
            ((FieldReference)i.Operand).FullName.EndsWith(" JetPlayer::gunTip")).Next;
        var speed=code.Single(i=>i.OpCode==OpCodes.Stfld &&
            ((FieldReference)i.Operand).FullName.EndsWith(" ProjectileBase::speed"));
        if(tip.OpCode!=OpCodes.Callvirt || ((MethodReference)tip.Operand).Name!="get_position" ||
            update.Variables[28].VariableType.Name!="PlayerBulletBase")
            throw new System.InvalidOperationException("JetPlayer bullet changed");
        phoenix.OpCode=tip.OpCode=OpCodes.Call;
        phoenix.Operand=game.ImportReference(vr.Methods.Single(m=>m.Name=="PhoenixOrigin"));
        tip.Operand=game.ImportReference(vr.Methods.Single(m=>m.Name=="ShotOrigin"));
        var il=update.GetILProcessor();
        var next=speed.Next;
        il.InsertBefore(next,il.Create(OpCodes.Ldloc,update.Variables[28]));
        il.InsertBefore(next,il.Create(OpCodes.Call,
            game.ImportReference(vr.Methods.Single(m=>m.Name=="ShowShot"))));
    }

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
        CacheHealthFade(game);
        PatchShots(game,vr);
        game.Write(args[2]);
    }
}
