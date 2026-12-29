using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace U2MultiPatcher
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            bool noPause = args.Any(a => a.Equals("--no-pause", StringComparison.OrdinalIgnoreCase));
            bool patchOnly = args.Any(a => a.Equals("--patch-only", StringComparison.OrdinalIgnoreCase));
            bool devHelper = args.Any(a => a.Equals("--dev-helper", StringComparison.OrdinalIgnoreCase));
            bool showHelp = args.Any(a => a == "--help" || a == "-h");

            if (showHelp)
            {
                Console.WriteLine("8BitDo Ultimate Software V2 Multi-Button Patch Builder");
                Console.WriteLine("使い方:");
                Console.WriteLine("  PatchBuilder.exe [公式アプリフォルダ] [--patch-only] [--no-pause] [--dev-helper]");
                Console.WriteLine("  - 引数なし: 8BitDo_Ultimate_Software_V2_Windows または同一フォルダから公式 exe を自動検出");
                Console.WriteLine("  - --patch-only: 既存 PatchedApp\\*.orig に対して IL パッチのみ再適用");
                Console.WriteLine("  - --dev-helper: 埋め込みリソースではなくローカルビルドの U2MultiPatchHelper.dll を使用");
                return 0;
            }

            try
            {
                Console.WriteLine("=== 8BitDo Ultimate Software V2 Multi-Button Patch Builder ===");
                string patchedDir;

                if (patchOnly)
                {
                    patchedDir = Path.GetFullPath("PatchedApp");
                    string helperDst = Path.Combine(patchedDir, "U2MultiPatchHelper.dll");
                    RebuildPipeline.ExtractHelperDll(helperDst, devHelper);
                }
                else
                {
                    var (srcDir, outDir) = RebuildPipeline.ResolveDirectories(args);
                    Console.WriteLine("Source: " + srcDir);
                    Console.WriteLine("Output: " + outDir);
                    RebuildPipeline.PreparePatchedApp(srcDir, outDir, devHelper);
                    patchedDir = outDir;
                }

                Console.WriteLine("[6/6] Running IL patcher with compatibility checks...");
                ApplyIlPatch(patchedDir);

                Console.WriteLine("\n=== DONE: PatchedApp rebuilt successfully ===");
                Console.WriteLine("起動: " + Path.Combine(patchedDir, "8BitDo Ultimate Software V2.exe"));
                Console.WriteLine("※ 実行には Microsoft .NET Windows Desktop Runtime 6.0 以降 (x86) が必要です。");
                MaybePause(noPause);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("\n[ERROR] " + ex.Message);
                MaybePause(noPause);
                return 1;
            }
        }

        private static void MaybePause(bool noPause)
        {
            if (noPause || Console.IsInputRedirected) return;
            Console.WriteLine("\n何かキーを押すと終了します...");
            try { Console.ReadKey(true); } catch { }
        }

        private static void ApplyIlPatch(string patchedDir)
        {
            string origDll = Path.Combine(patchedDir, "8BitDo Ultimate Software V2.dll.orig");
            string outDll = Path.Combine(patchedDir, "8BitDo Ultimate Software V2.dll");
            string helperDst = Path.Combine(patchedDir, "U2MultiPatchHelper.dll");

            if (!File.Exists(origDll))
            {
                throw new Exception("Original backup DLL not found: " + origDll);
            }
            if (!File.Exists(helperDst))
            {
                throw new Exception("Helper DLL not found: " + helperDst);
            }

            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(patchedDir);

            using var helperAsm = AssemblyDefinition.ReadAssembly(helperDst, new ReaderParameters { AssemblyResolver = resolver });
            var hookType = helperAsm.MainModule.GetType("U2MultiPatchHelper.Hook")
                ?? throw new Exception("U2MultiPatchHelper.Hook not found in helper DLL");
            var handleClickSrc = hookType.Methods.FirstOrDefault(m => m.Name == "HandleMappingClick")
                ?? throw new Exception("Hook.HandleMappingClick not found in helper DLL");
            var afterRefreshSrc = hookType.Methods.FirstOrDefault(m => m.Name == "AfterRefreshMappingUI")
                ?? throw new Exception("Hook.AfterRefreshMappingUI not found in helper DLL");

            var asm = AssemblyDefinition.ReadAssembly(origDll, new ReaderParameters { AssemblyResolver = resolver });
            using var _asmGuard = asm;
            var mod = asm.MainModule;

            // 0. Failsafe compatibility checks for future official updates
            VerifyCompatibility(mod);

            var handleClickRef = mod.ImportReference(handleClickSrc);
            var afterRefreshRef = mod.ImportReference(afterRefreshSrc);

            // 1. Add `public uint RawMask;` field to AdvanceSuper.Data.S_KeyMapping
            var skmType = mod.GetType("AdvanceSuper.Data.S_KeyMapping");
            if (skmType == null) throw new Exception("S_KeyMapping not found");
            var rawMaskField = skmType.Fields.FirstOrDefault(f => f.Name == "RawMask");
            if (rawMaskField == null)
            {
                rawMaskField = new FieldDefinition("RawMask", FieldAttributes.Public, mod.TypeSystem.UInt32);
                skmType.Fields.Add(rawMaskField);
                Console.WriteLine("[1/5] Added S_KeyMapping.RawMask (uint)");
            }

            // 2. Patch BasicAdvanceUIData.dataWithMapKey(uint mapkey, S_ButtonKeyType type)
            var basicUi = mod.GetType("AdvanceSuper.AdvancesUI.BasicAdvanceUIData");
            if (basicUi == null) throw new Exception("BasicAdvanceUIData not found");
            var dataWithMapKey = basicUi.Methods.FirstOrDefault(m =>
                m.Name == "dataWithMapKey" && m.Parameters.Count == 2 &&
                m.Parameters[0].ParameterType.MetadataType == MetadataType.UInt32)
                ?? throw new Exception("BasicAdvanceUIData.dataWithMapKey(uint, S_ButtonKeyType) not found");
            {
                var il = dataWithMapKey.Body.GetILProcessor();
                var returns = dataWithMapKey.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList();
                if (returns.Count == 0) throw new Exception("No ret in dataWithMapKey");
                foreach (var ret in returns)
                {
                    // Stack at ret: [S_KeyMapping]
                    var dup = il.Create(OpCodes.Dup);
                    il.InsertBefore(ret, dup);
                    il.InsertBefore(ret, il.Create(OpCodes.Ldarg_1)); // uint mapkey
                    il.InsertBefore(ret, il.Create(OpCodes.Stfld, rawMaskField));
                    RedirectBranchTargets(dataWithMapKey.Body, ret, dup);
                }
                Console.WriteLine($"[2/5] Patched BasicAdvanceUIData.dataWithMapKey(uint, S_ButtonKeyType) ({returns.Count} ret site(s))");
            }

            // 3. Patch BasicAdvanceUIData.mapKeyWith(MAP_KEY_E, S_ButtonKeyType, List<S_KeyMapping>)
            var mapKeyWith = basicUi.Methods.FirstOrDefault(m => m.Name == "mapKeyWith" && m.Parameters.Count == 3)
                ?? throw new Exception("BasicAdvanceUIData.mapKeyWith(MAP_KEY_E, S_ButtonKeyType, List<S_KeyMapping>) not found");
            {
                var il = mapKeyWith.Body.GetILProcessor();
                var getMappingCall = mapKeyWith.Body.Instructions.FirstOrDefault(i =>
                    (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) &&
                    i.Operand is MethodReference mr && mr.Name == "get_Mapping");
                if (getMappingCall == null) throw new Exception("get_Mapping call not found in mapKeyWith");

                // Pattern right before get_Mapping is: ldloc <s_KeyMapping>; callvirt get_Mapping; call keyMapWith; ret
                var loadSkm = getMappingCall.Previous;
                if (loadSkm == null || (!loadSkm.OpCode.Name.StartsWith("ldloc")))
                {
                    throw new Exception("Unexpected IL before get_Mapping: " + loadSkm);
                }

                // Clone the ldloc instruction to inspect RawMask before falling back to keyMapWith
                Instruction cloneLoad1 = CloneLdloc(il, loadSkm);

                var rawLocal = new VariableDefinition(mod.TypeSystem.UInt32);
                mapKeyWith.Body.Variables.Add(rawLocal);
                mapKeyWith.Body.InitLocals = true;

                // Before `ldarg.0` (which precedes loadSkm for instance call keyMapWith(this, s_KeyMapping.Mapping)):
                // Find the ldarg.0 right before loadSkm if present
                Instruction anchor = loadSkm;
                if (loadSkm.Previous != null && loadSkm.Previous.OpCode == OpCodes.Ldarg_0)
                {
                    anchor = loadSkm.Previous;
                }

                // Redirect any existing branches targeting anchor to the new RawMask check
                RedirectBranchTargets(mapKeyWith.Body, anchor, cloneLoad1);

                // Check: uint r = s_KeyMapping.RawMask; if (r != 0) return r;
                var skipLbl = anchor;
                il.InsertBefore(anchor, cloneLoad1);
                il.InsertBefore(anchor, il.Create(OpCodes.Ldfld, rawMaskField));
                il.InsertBefore(anchor, il.Create(OpCodes.Stloc, rawLocal));
                il.InsertBefore(anchor, il.Create(OpCodes.Ldloc, rawLocal));
                il.InsertBefore(anchor, il.Create(OpCodes.Brfalse, skipLbl));
                il.InsertBefore(anchor, il.Create(OpCodes.Ldloc, rawLocal));
                il.InsertBefore(anchor, il.Create(OpCodes.Ret));
                Console.WriteLine("[3/5] Patched BasicAdvanceUIData.mapKeyWith to honor S_KeyMapping.RawMask");
            }

            // 4. Patch MappingView.Mapping_Click(object sender, RoutedEventArgs e)
            var mappingView = mod.GetType("AdvanceSuper.View.View_Mapping.MappingView");
            if (mappingView == null) throw new Exception("MappingView not found");
            var mappingClick = mappingView.Methods.FirstOrDefault(m => m.Name == "Mapping_Click" && m.Parameters.Count == 2)
                ?? throw new Exception("MappingView.Mapping_Click not found");
            {
                var il = mappingClick.Body.GetILProcessor();
                var first = mappingClick.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, handleClickRef));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                Console.WriteLine("[4/5] Patched MappingView.Mapping_Click");
            }

            // 5. Patch MappingView.RefreshMappingUI()
            var refreshUi = mappingView.Methods.FirstOrDefault(m => m.Name == "RefreshMappingUI" && m.Parameters.Count == 0)
                ?? throw new Exception("MappingView.RefreshMappingUI not found");
            {
                var il = refreshUi.Body.GetILProcessor();
                var returns = refreshUi.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList();
                foreach (var ret in returns)
                {
                    // Insert call before ret, redirecting any branch (including switch) targeting ret to the new ldarg.0
                    var callLd = il.Create(OpCodes.Ldarg_0);
                    var callInst = il.Create(OpCodes.Call, afterRefreshRef);
                    il.InsertBefore(ret, callLd);
                    il.InsertBefore(ret, callInst);
                    RedirectBranchTargets(refreshUi.Body, ret, callLd);
                }
                Console.WriteLine($"[5/5] Patched MappingView.RefreshMappingUI ({returns.Count} ret site(s))");
            }

            // 6. Suppress .NET debug file logging (LogHelper.LogWrite / LogWrite1)
            var logHelper = mod.GetType("AdvanceSuper.Tools.LogHelper");
            if (logHelper != null)
            {
                int suppressed = 0;
                foreach (var lm in logHelper.Methods.Where(m => m.Name == "LogWrite" || m.Name == "LogWrite1"))
                {
                    lm.Body.Instructions.Clear();
                    lm.Body.ExceptionHandlers.Clear();
                    lm.Body.Variables.Clear();
                    lm.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ret));
                    suppressed++;
                }
                Console.WriteLine($"[6/6] Suppressed LogHelper file logging ({suppressed} method(s))");
            }

            asm.Write(outDll);
            Console.WriteLine("  Successfully wrote patched DLL: " + outDll);
        }

        private static void VerifyCompatibility(ModuleDefinition mod)
        {
            Console.WriteLine("[0/6] Running compatibility checks...");

            // Verify map_key_t_Pro3.key is uint[]
            var mapKeyStruct = mod.GetType("AdvanceSuper.Advances.map_key_t_Pro3");
            if (mapKeyStruct == null)
                throw new Exception("Compatibility check failed: type map_key_t_Pro3 not found.");
            var keyField = mapKeyStruct.Fields.FirstOrDefault(f => f.Name == "key");
            if (keyField == null || keyField.FieldType.FullName != "System.UInt32[]")
                throw new Exception("Compatibility check failed: map_key_t_Pro3.key is not uint[].");

            // Verify custom_config_record_t_u2.map_key exists
            var u2Rec = mod.GetType("AdvanceSuper.Advances.Ultimate2_4Advance2/custom_config_record_t_u2");
            if (u2Rec == null)
                throw new Exception("Compatibility check failed: custom_config_record_t_u2 not found.");
            if (!u2Rec.Fields.Any(f => f.Name == "map_key"))
                throw new Exception("Compatibility check failed: custom_config_record_t_u2.map_key not found.");

            // Verify BasicAdvanceUIData KEY_*_MAP initializers match expected bitmask values
            var basicUi = mod.GetType("AdvanceSuper.AdvancesUI.BasicAdvanceUIData");
            if (basicUi == null)
                throw new Exception("Compatibility check failed: BasicAdvanceUIData not found.");
            var ctor = basicUi.Methods.FirstOrDefault(m => m.Name == ".ctor" && m.Parameters.Count == 0);
            if (ctor == null)
                throw new Exception("Compatibility check failed: BasicAdvanceUIData..ctor not found.");

            var expected = new (string fieldName, uint value)[]
            {
                ("KEY_A_MAP", 0x2000u),
                ("KEY_B_MAP", 0x1000u),
                ("KEY_X_MAP", 0x0010u),
                ("KEY_Y_MAP", 0x0020u),
                ("KEY_L1_MAP", 0x0400u),
                ("KEY_R1_MAP", 0x0800u),
                ("KEY_L2_MAP", 0x4000u),
                ("KEY_R2_MAP", 0x20000u),
                ("KEY_L3_MAP", 0x0002u),
                ("KEY_R3_MAP", 0x0004u),
                ("KEY_SELECT_MAP", 0x0008u),
                ("KEY_START_MAP", 0x0001u),
                ("KEY_HOME_MAP", 0x8000u),
                ("DIR_UP_MAP", 0x0200u),
                ("DIR_DOWN_MAP", 0x0100u),
                ("DIR_LEFT_MAP", 0x0080u),
                ("DIR_RIGHT_MAP", 0x0040u),
            };

            var found = new System.Collections.Generic.Dictionary<string, uint>();
            var ins = ctor.Body.Instructions;
            for (int i = 1; i < ins.Count; i++)
            {
                if (ins[i].OpCode == OpCodes.Stfld && ins[i].Operand is FieldReference fr)
                {
                    if (TryReadConstUInt(ins[i - 1], out uint val))
                    {
                        found[fr.Name] = val;
                    }
                }
            }

            foreach (var (name, expVal) in expected)
            {
                if (!found.TryGetValue(name, out uint actVal))
                    throw new Exception($"Compatibility check failed: {name} initializer not found.");
                if (actVal != expVal)
                    throw new Exception($"Compatibility check failed: {name} changed (expected 0x{expVal:X}, got 0x{actVal:X}).");
            }

            Console.WriteLine($"  Verified {expected.Length} KEY_*_MAP bitmask constants and map_key_t_Pro3 layout.");
        }

        private static bool TryReadConstUInt(Instruction ins, out uint value)
        {
            value = 0;
            switch (ins.OpCode.Code)
            {
                case Code.Ldc_I4_0: value = 0; return true;
                case Code.Ldc_I4_1: value = 1; return true;
                case Code.Ldc_I4_2: value = 2; return true;
                case Code.Ldc_I4_3: value = 3; return true;
                case Code.Ldc_I4_4: value = 4; return true;
                case Code.Ldc_I4_5: value = 5; return true;
                case Code.Ldc_I4_6: value = 6; return true;
                case Code.Ldc_I4_7: value = 7; return true;
                case Code.Ldc_I4_8: value = 8; return true;
                case Code.Ldc_I4_S:
                    value = unchecked((uint)(sbyte)ins.Operand);
                    return true;
                case Code.Ldc_I4:
                    value = unchecked((uint)(int)ins.Operand);
                    return true;
                default:
                    return false;
            }
        }

        private static void RedirectBranchTargets(MethodBody body, Instruction oldTarget, Instruction newTarget)
        {
            foreach (var ins in body.Instructions)
            {
                if (ReferenceEquals(ins.Operand, oldTarget))
                {
                    ins.Operand = newTarget;
                }
                else if (ins.Operand is Instruction[] targets)
                {
                    for (int i = 0; i < targets.Length; i++)
                    {
                        if (ReferenceEquals(targets[i], oldTarget))
                        {
                            targets[i] = newTarget;
                        }
                    }
                }
            }
        }

        private static Instruction CloneLdloc(ILProcessor il, Instruction src)
        {
            if (src.Operand is VariableDefinition vd)
            {
                return il.Create(src.OpCode, vd);
            }
            return il.Create(src.OpCode);
        }
    }
}
