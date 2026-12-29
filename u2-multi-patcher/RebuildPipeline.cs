using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace U2MultiPatcher
{
    internal static class RebuildPipeline
    {
        private const string MAIN_EXE_NAME = "8BitDo Ultimate Software V2.exe";
        private const string MAIN_DLL_NAME = "8BitDo Ultimate Software V2.dll";
        private const string DEPS_NAME = "8BitDo Ultimate Software V2.deps.json";
        private const string RUNTIME_CFG_NAME = "8BitDo Ultimate Software V2.runtimeconfig.json";
        private const string APP_CFG_NAME = "8BitDo Ultimate Software V2.dll.config";
        private const string HELPER_DLL_NAME = "U2MultiPatchHelper.dll";

        private static readonly byte[] BundleSignature =
        {
            0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38,
            0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
            0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18,
            0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae
        };

        private static readonly string[] RuntimeFilesToCopy =
        {
            "8BitDoAdvance.dll",
            "dfu4.exe",
            "DriverLibrary.xml",
            "n64nulldata.ini",
            "RTKHIDKit.dll",
        };

        internal sealed class BundleEntry
        {
            public string RelativePath = "";
            public byte FileType;
            public long Offset;
            public long Size;
            public long CompressedSize;
        }

        public static (string srcDir, string outDir) ResolveDirectories(string[] args)
        {
            // Explicit directory arg (supports drag & drop of official folder)
            string argPath = args.FirstOrDefault(a => !a.StartsWith("-"));
            if (!string.IsNullOrEmpty(argPath))
            {
                string full = Path.GetFullPath(argPath);
                if (File.Exists(full)) full = Path.GetDirectoryName(full);
                if (Directory.Exists(full) && File.Exists(Path.Combine(full, MAIN_EXE_NAME)))
                {
                    string outDir = Path.Combine(Path.GetDirectoryName(full) ?? full, "PatchedApp");
                    return (full, outDir);
                }
                throw new Exception($"指定パスに {MAIN_EXE_NAME} が見つかりません: {argPath}");
            }

            // Probe current directory and executable directory
            string[] bases = new[] { Environment.CurrentDirectory, AppContext.BaseDirectory }
                .Where(p => !string.IsNullOrEmpty(p))
                .Select(p => Path.GetFullPath(p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (string b in bases)
            {
                string sub = Path.Combine(b, "8BitDo_Ultimate_Software_V2_Windows");
                if (File.Exists(Path.Combine(sub, MAIN_EXE_NAME)))
                {
                    return (sub, Path.Combine(b, "PatchedApp"));
                }
                if (File.Exists(Path.Combine(b, MAIN_EXE_NAME)))
                {
                    return (b, Path.Combine(b, "PatchedApp"));
                }
            }

            throw new Exception(
                $"公式アプリ ({MAIN_EXE_NAME}) が見つかりませんでした。\n" +
                "8BitDo_Ultimate_Software_V2_Windows フォルダを配置するか、\n" +
                "公式アプリのあるフォルダを PatchBuilder.exe にドラッグ＆ドロップしてください。");
        }

        public static void EnsurePatchedAppNotRunning(string outDir)
        {
            string normOut = Path.GetFullPath(outDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    string path = proc.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(path) &&
                        path.StartsWith(normOut, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new Exception($"PatchedApp 内のプロセスが起動中です。終了してから再実行してください: {proc.ProcessName}");
                    }
                }
                catch (Exception ex) when (ex.Message.StartsWith("PatchedApp 内のプロセス"))
                {
                    throw;
                }
                catch
                {
                    // Ignore inaccessible system processes
                }
            }
        }

        public static void ExtractHelperDll(string dstPath, bool allowDevHelper = false)
        {
            if (allowDevHelper)
            {
                string[] devCandidates =
                {
                    Path.Combine(Environment.CurrentDirectory, "U2MultiPatchHelper", "bin", HELPER_DLL_NAME),
                    Path.Combine(AppContext.BaseDirectory, "U2MultiPatchHelper", "bin", HELPER_DLL_NAME),
                };
                foreach (string c in devCandidates)
                {
                    if (File.Exists(c))
                    {
                        File.Copy(c, dstPath, overwrite: true);
                        Console.WriteLine("  Helper DLL (dev build): " + c);
                        return;
                    }
                }
                Console.WriteLine("  [WARN] --dev-helper 指定ですがローカルビルドが見つからないため埋め込みリソースを使用します。");
            }

            Assembly self = typeof(RebuildPipeline).Assembly;
            using Stream res = self.GetManifestResourceStream(HELPER_DLL_NAME);
            if (res == null)
            {
                throw new Exception($"埋め込みリソース {HELPER_DLL_NAME} が見つかりませんでした。");
            }
            using FileStream fs = File.Create(dstPath);
            res.CopyTo(fs);
            Console.WriteLine("  Helper DLL (embedded): " + dstPath);
        }

        private static void EnsureDistinctDirectories(string srcDir, string outDir)
        {
            string normSrc = Path.GetFullPath(srcDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string normOut = Path.GetFullPath(outDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (normSrc.Equals(normOut, StringComparison.OrdinalIgnoreCase) ||
                normSrc.StartsWith(normOut, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception(
                    $"出力先 ({outDir}) が公式アプリフォルダ ({srcDir}) と同一または親フォルダのため中断しました。\n" +
                    "公式アプリフォルダの名前を PatchedApp 以外に変更してから再実行してください。");
            }
        }

        public static void PreparePatchedApp(string srcDir, string outDir, bool allowDevHelper = false)
        {
            EnsureDistinctDirectories(srcDir, outDir);
            string srcExe = Path.Combine(srcDir, MAIN_EXE_NAME);
            EnsurePatchedAppNotRunning(outDir);

            // 1. Locate & parse .NET Single-File Bundle
            Console.WriteLine("[1/6] Locating .NET Single-File Bundle...");
            long sigOff = FindBundleSignature(srcExe);
            var (major, minor, bundleId, entries) = ReadBundleManifest(srcExe, sigOff);
            Console.WriteLine($"  Bundle v{major}.{minor}, id={bundleId}, files={entries.Count}, sig_off=0x{sigOff:x}");

            var depsEntry = entries.FirstOrDefault(e => e.RelativePath == DEPS_NAME);
            if (depsEntry == null)
            {
                throw new Exception($"バンドル内に {DEPS_NAME} が見つかりません。");
            }

            string rawDepsJson;
            using (var fs = File.OpenRead(srcExe))
            {
                fs.Seek(depsEntry.Offset, SeekOrigin.Begin);
                byte[] buf = new byte[depsEntry.Size];
                ReadExact(fs, buf, 0, buf.Length);
                rawDepsJson = Encoding.UTF8.GetString(buf);
            }
            var (cleanDepsJson, neededDlls) = BuildCleanDepsJson(rawDepsJson);

            // 2. Recreate clean PatchedApp directory
            Console.WriteLine("[2/6] Extracting app/third-party DLLs to PatchedApp...");
            if (Directory.Exists(outDir))
            {
                Directory.Delete(outDir, recursive: true);
            }
            Directory.CreateDirectory(outDir);

            int extracted = 0;
            using (var fs = File.OpenRead(srcExe))
            {
                foreach (var e in entries)
                {
                    if (e.RelativePath.Contains('/') || e.RelativePath.Contains('\\'))
                        continue;
                    string bn = Path.GetFileName(e.RelativePath);
                    if (!neededDlls.Contains(bn))
                        continue;

                    fs.Seek(e.Offset, SeekOrigin.Begin);
                    string dst = Path.Combine(outDir, bn);
                    using (var outFs = File.Create(dst))
                    {
                        CopyExact(fs, outFs, e.Size);
                    }
                    extracted++;
                }
            }
            Console.WriteLine($"  Extracted {extracted} required managed DLL(s)");

            string mainDll = Path.Combine(outDir, MAIN_DLL_NAME);
            File.Copy(mainDll, mainDll + ".orig", overwrite: true);

            File.WriteAllText(Path.Combine(outDir, DEPS_NAME), cleanDepsJson, new UTF8Encoding(false));

            var runtimeCfg = new
            {
                runtimeOptions = new
                {
                    tfm = "net5.0",
                    rollForward = "Major",
                    frameworks = new[]
                    {
                        new { name = "Microsoft.NETCore.App", version = "5.0.17" },
                        new { name = "Microsoft.WindowsDesktop.App", version = "5.0.17" },
                    },
                    configProperties = new Dictionary<string, bool>
                    {
                        ["System.Reflection.Metadata.MetadataUpdater.IsSupported"] = false
                    }
                }
            };
            File.WriteAllText(
                Path.Combine(outDir, RUNTIME_CFG_NAME),
                JsonSerializer.Serialize(runtimeCfg, new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));

            // 3. Extract clean standalone x86 apphost
            Console.WriteLine("[3/6] Extracting standalone x86 apphost...");
            ExtractCleanApphost(srcExe, Path.Combine(outDir, MAIN_EXE_NAME), sigOff);
            File.WriteAllText(
                Path.Combine(outDir, "RunPatched.bat"),
                "@echo off\r\ncd /d \"%~dp0\"\r\nstart \"\" \"" + MAIN_EXE_NAME + "\"\r\n",
                Encoding.ASCII);

            // 4. Copy native DLLs, data/, config (Autoupdate=False), and patch 8BitDoAdvance.dll
            Console.WriteLine("[4/6] Copying native files, config, and patching 8BitDoAdvance.dll...");
            foreach (string fn in RuntimeFilesToCopy)
            {
                string src = Path.Combine(srcDir, fn);
                string dst = Path.Combine(outDir, fn);
                if (!File.Exists(src)) continue;
                if (fn.Equals("8BitDoAdvance.dll", StringComparison.OrdinalIgnoreCase))
                {
                    PatchNativeDebugLogs(src, dst);
                }
                else
                {
                    File.Copy(src, dst, overwrite: true);
                }
            }

            string cfgSrc = Path.Combine(srcDir, APP_CFG_NAME);
            string cfgDst = Path.Combine(outDir, APP_CFG_NAME);
            if (File.Exists(cfgSrc))
            {
                DisableAutoupdateConfig(cfgSrc, cfgDst);
            }

            string dataSrc = Path.Combine(srcDir, "data");
            string dataDst = Path.Combine(outDir, "data");
            if (Directory.Exists(dataSrc))
            {
                CopyDirectory(dataSrc, dataDst);
            }

            // 5. Place helper DLL (embedded resource, or dev build when --dev-helper is specified)
            Console.WriteLine("[5/6] Installing U2MultiPatchHelper.dll...");
            ExtractHelperDll(Path.Combine(outDir, HELPER_DLL_NAME), allowDevHelper);
        }

        private static long FindBundleSignature(string exePath)
        {
            const int chunkSize = 16 * 1024 * 1024;
            int overlap = BundleSignature.Length;
            byte[] buf = new byte[chunkSize + overlap];
            long pos = 0;
            long lastFound = -1;

            using var fs = File.OpenRead(exePath);
            while (pos < fs.Length)
            {
                fs.Seek(pos, SeekOrigin.Begin);
                int read = fs.Read(buf, 0, buf.Length);
                if (read <= 0) break;

                int idx = IndexOfBytes(buf, read, BundleSignature, 0);
                while (idx != -1)
                {
                    lastFound = pos + idx;
                    idx = IndexOfBytes(buf, read, BundleSignature, idx + 1);
                }
                if (read <= chunkSize) break;
                pos += chunkSize;
            }

            if (lastFound < 0)
                throw new Exception(".NET Single-File Bundle シグネチャが見つかりませんでした。");
            return lastFound;
        }

        private static (uint major, uint minor, string bundleId, List<BundleEntry> entries) ReadBundleManifest(string exePath, long sigOffset)
        {
            using var fs = File.OpenRead(exePath);
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

            fs.Seek(sigOffset - 8, SeekOrigin.Begin);
            long headerOffset = br.ReadInt64();
            fs.Seek(headerOffset, SeekOrigin.Begin);

            uint major = br.ReadUInt32();
            uint minor = br.ReadUInt32();
            uint fileCount = br.ReadUInt32();
            int idLen = br.ReadByte();
            string bundleId = Encoding.UTF8.GetString(br.ReadBytes(idLen));

            if (major >= 2)
            {
                br.ReadBytes(40); // deps, runtimeconfig, flags
            }

            var entries = new List<BundleEntry>((int)fileCount);
            for (uint i = 0; i < fileCount; i++)
            {
                long offset = br.ReadInt64();
                long size = br.ReadInt64();
                long compSize = major >= 6 ? br.ReadInt64() : 0;
                byte ftype = br.ReadByte();
                int pathLen = Read7BitEncodedInt(br);
                string relPath = Encoding.UTF8.GetString(br.ReadBytes(pathLen));

                entries.Add(new BundleEntry
                {
                    RelativePath = relPath,
                    FileType = ftype,
                    Offset = offset,
                    Size = size,
                    CompressedSize = compSize,
                });
            }

            if (entries.Any(e => e.CompressedSize != 0))
            {
                throw new Exception("圧縮バンドル (Bundle v6+ compression) が検出されました。展開ロジックの拡張が必要です。");
            }
            return (major, minor, bundleId, entries);
        }

        private static (string cleanJson, HashSet<string> neededDlls) BuildCleanDepsJson(string rawDepsJson)
        {
            JsonObject root = JsonNode.Parse(rawDepsJson).AsObject();
            string origRt = root["runtimeTarget"]["name"].GetValue<string>();
            JsonObject origTargets = root["targets"][origRt].AsObject();

            string mainKey = null;
            foreach (var kv in origTargets)
            {
                if (kv.Value is JsonObject info && info["runtime"] is JsonObject rt && rt.ContainsKey(MAIN_DLL_NAME))
                {
                    mainKey = kv.Key;
                    break;
                }
            }
            if (mainKey == null)
                throw new Exception("deps.json 内にメイン DLL エントリが見つかりませんでした。");

            string tfm = origRt.Split('/')[0];
            var dstTargets = new JsonObject();
            var dstLibs = new JsonObject();
            var neededDlls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var kv in origTargets)
            {
                string pkg = kv.Key;
                if (pkg.StartsWith("runtimepack.", StringComparison.Ordinal) ||
                    pkg.StartsWith("Microsoft.NETCore", StringComparison.Ordinal) ||
                    pkg.StartsWith("Microsoft.WindowsDesktop", StringComparison.Ordinal))
                {
                    continue;
                }

                var newInfo = new JsonObject();
                if (kv.Value is JsonObject info)
                {
                    if (info["dependencies"] is JsonObject deps)
                    {
                        var newDeps = new JsonObject();
                        foreach (var d in deps)
                        {
                            if (!d.Key.StartsWith("runtimepack.", StringComparison.Ordinal))
                            {
                                newDeps[d.Key] = d.Value?.DeepClone();
                            }
                        }
                        if (newDeps.Count > 0) newInfo["dependencies"] = newDeps;
                    }
                    if (info["runtime"] is JsonObject rt)
                    {
                        var newRt = new JsonObject();
                        foreach (var r in rt)
                        {
                            string bn = Path.GetFileName(r.Key);
                            newRt[bn] = r.Value?.DeepClone() ?? new JsonObject();
                            neededDlls.Add(bn);
                        }
                        newInfo["runtime"] = newRt;
                    }
                }

                dstTargets[pkg] = newInfo;
                dstLibs[pkg] = new JsonObject
                {
                    ["type"] = "project",
                    ["serviceable"] = false,
                    ["sha512"] = ""
                };
            }

            const string helperKey = "U2MultiPatchHelper/1.0.0";
            dstTargets[helperKey] = new JsonObject
            {
                ["runtime"] = new JsonObject
                {
                    [HELPER_DLL_NAME] = new JsonObject()
                }
            };
            dstLibs[helperKey] = new JsonObject
            {
                ["type"] = "project",
                ["serviceable"] = false,
                ["sha512"] = ""
            };

            var mainObj = dstTargets[mainKey].AsObject();
            if (mainObj["dependencies"] is not JsonObject mainDeps)
            {
                mainDeps = new JsonObject();
                mainObj["dependencies"] = mainDeps;
            }
            mainDeps["U2MultiPatchHelper"] = "1.0.0";

            var clean = new JsonObject
            {
                ["runtimeTarget"] = new JsonObject { ["name"] = tfm, ["signature"] = "" },
                ["compilationOptions"] = new JsonObject(),
                ["targets"] = new JsonObject { [tfm] = dstTargets },
                ["libraries"] = dstLibs
            };

            return (clean.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), neededDlls);
        }

        private static void ExtractCleanApphost(string srcExe, string dstExe, long sigOffset)
        {
            byte[] host;
            using (var fs = File.OpenRead(srcExe))
            {
                byte[] hdr = new byte[4096];
                ReadExact(fs, hdr, 0, hdr.Length);

                int peOff = BitConverter.ToInt32(hdr, 0x3C);
                if (peOff < 0 || peOff + 26 > hdr.Length)
                    throw new Exception("無効な PE ヘッダーオフセットが検出されました。");
                ushort numSec = BitConverter.ToUInt16(hdr, peOff + 6);
                ushort optSz = BitConverter.ToUInt16(hdr, peOff + 20);
                ushort optMagic = BitConverter.ToUInt16(hdr, peOff + 24);
                int secOff = peOff + 24 + optSz;

                fs.Seek(secOff, SeekOrigin.Begin);
                int maxEnd = 0;
                byte[] sh = new byte[40];
                for (int i = 0; i < numSec; i++)
                {
                    ReadExact(fs, sh, 0, 40);
                    int rsz = BitConverter.ToInt32(sh, 16);
                    int ro = BitConverter.ToInt32(sh, 20);
                    if (ro + rsz > maxEnd) maxEnd = ro + rsz;
                }

                fs.Seek(0, SeekOrigin.Begin);
                host = new byte[maxEnd];
                ReadExact(fs, host, 0, maxEnd);

                byte[] targetNameBytes = Encoding.ASCII.GetBytes(MAIN_DLL_NAME + "\0");
                if (IndexOfBytes(host, host.Length, targetNameBytes, 0) < 0)
                {
                    throw new Exception("apphost 内にターゲット DLL 名が見つかりませんでした。");
                }

                // Clear Single-File bundle header offset (8 bytes before signature)
                if (sigOffset < 8 || sigOffset > host.Length)
                {
                    throw new Exception($"バンドルシグネチャ位置 (0x{sigOffset:x}) が apphost 範囲外 (0x{host.Length:x}) です。");
                }
                Buffer.BlockCopy(BitConverter.GetBytes(0L), 0, host, (int)(sigOffset - 8), 8);

                // Clear Authenticode Security Directory (data dir index 4)
                int ddBase = peOff + 24 + (optMagic == 0x10B ? 96 : 112);
                int secDirOff = ddBase + 4 * 8;
                if (secDirOff + 8 > host.Length)
                {
                    throw new Exception("PE Security Directory が apphost 範囲外です。");
                }
                Buffer.BlockCopy(BitConverter.GetBytes(0L), 0, host, secDirOff, 8);
            }

            File.WriteAllBytes(dstExe, host);
            Console.WriteLine($"  Extracted clean apphost ({host.Length:N0} bytes)");
        }

        private static void DisableAutoupdateConfig(string srcCfg, string dstCfg)
        {
            string text = File.ReadAllText(srcCfg, Encoding.UTF8);
            var rx = new Regex(
                @"(<setting\s+name=""Autoupdate""[^>]*>\s*<value>)True(</value>)",
                RegexOptions.IgnoreCase);
            bool matched = rx.IsMatch(text);
            string updated = rx.Replace(text, "$1False$2");
            File.WriteAllText(dstCfg, updated, new UTF8Encoding(false));
            Console.WriteLine(matched
                ? "  Config: Autoupdate set to False"
                : "  Config: Autoupdate already False or not matched (copied as-is)");
        }

        private static void PatchNativeDebugLogs(string srcDll, string dstDll)
        {
            File.Copy(srcDll, dstDll + ".orig", overwrite: true);
            byte[] data = File.ReadAllBytes(srcDll);

            int peOff = BitConverter.ToInt32(data, 0x3C);
            if (peOff < 0 || peOff + 26 > data.Length)
            {
                Console.WriteLine("  [WARN] 8BitDoAdvance.dll: invalid PE header; skipping log patch");
                File.WriteAllBytes(dstDll, data);
                return;
            }
            ushort numSec = BitConverter.ToUInt16(data, peOff + 6);
            ushort optSz = BitConverter.ToUInt16(data, peOff + 20);
            ushort optMagic = BitConverter.ToUInt16(data, peOff + 24);
            if (optMagic != 0x10B)
            {
                Console.WriteLine($"  [WARN] 8BitDoAdvance.dll: expected PE32 (0x10B), got 0x{optMagic:X}; skipping log patch");
                File.WriteAllBytes(dstDll, data);
                return;
            }
            uint imageBase = BitConverter.ToUInt32(data, peOff + 24 + 28);
            int secOff = peOff + 24 + optSz;

            var sections = new List<(string name, uint va, int rsz, int ro)>();
            for (int i = 0; i < numSec; i++)
            {
                int o = secOff + i * 40;
                string name = Encoding.ASCII.GetString(data, o, 8).TrimEnd('\0');
                uint va = BitConverter.ToUInt32(data, o + 12);
                int rsz = BitConverter.ToInt32(data, o + 16);
                int ro = BitConverter.ToInt32(data, o + 20);
                sections.Add((name, va, rsz, ro));
            }

            (string name, uint va)? OffToVa(int off)
            {
                foreach (var s in sections)
                {
                    if (s.rsz > 0 && off >= s.ro && off < s.ro + s.rsz)
                    {
                        return (s.name, imageBase + s.va + (uint)(off - s.ro));
                    }
                }
                return null;
            }

            void SkipLog(string label, string utf16Token)
            {
                byte[] pat = Encoding.Unicode.GetBytes(utf16Token + "\0");
                int sOff = IndexOfBytes(data, data.Length, pat, 0);
                if (sOff < 0)
                {
                    Console.WriteLine($"  [SKIP] {label}: string not found");
                    return;
                }
                var sLoc = OffToVa(sOff);
                if (sLoc == null)
                {
                    Console.WriteLine($"  [WARN] {label}: string offset 0x{sOff:x} not mapped to section");
                    return;
                }

                byte[] pushPat = new byte[5];
                pushPat[0] = 0x68;
                Buffer.BlockCopy(BitConverter.GetBytes(sLoc.Value.va), 0, pushPat, 1, 4);

                var refs = new List<(int off, uint va)>();
                int pos = 0;
                while (true)
                {
                    int idx = IndexOfBytes(data, data.Length, pushPat, pos);
                    if (idx < 0) break;
                    var loc = OffToVa(idx);
                    if (loc != null && loc.Value.name == ".text")
                    {
                        refs.Add((idx, loc.Value.va));
                    }
                    pos = idx + 1;
                }

                if (refs.Count != 1)
                {
                    Console.WriteLine($"  [WARN] {label}: expected 1 ref, found {refs.Count}; skipping");
                    return;
                }

                int refOff = refs[0].off;
                int winStart = Math.Max(0, refOff - 0x160);
                // Pattern: 0f b6 05 ?? ?? ?? ??  85 c0  0f 85 <rel32>
                var matches = new List<(int jneOff, int rel)>();
                for (int i = winStart; i <= refOff - 15; i++)
                {
                    if (data[i] == 0x0F && data[i + 1] == 0xB6 && data[i + 2] == 0x05 &&
                        data[i + 7] == 0x85 && data[i + 8] == 0xC0 &&
                        data[i + 9] == 0x0F && data[i + 10] == 0x85)
                    {
                        int rel = BitConverter.ToInt32(data, i + 11);
                        matches.Add((i + 9, rel));
                    }
                }

                if (matches.Count != 1)
                {
                    Console.WriteLine($"  [WARN] {label}: expected 1 guard branch, found {matches.Count}; skipping");
                    return;
                }

                int jneOff = matches[0].jneOff;
                long targetOff = (long)jneOff + 6 + matches[0].rel;
                if (targetOff <= refOff || targetOff >= data.Length)
                {
                    Console.WriteLine($"  [WARN] {label}: unexpected guard branch target 0x{targetOff:x}; skipping");
                    return;
                }
                int targetRel = matches[0].rel + 1;
                uint jneVa = OffToVa(jneOff)?.va ?? 0;
                string oldHex = BitConverter.ToString(data, jneOff, 6).Replace("-", "").ToLowerInvariant();

                data[jneOff] = 0xE9;
                Buffer.BlockCopy(BitConverter.GetBytes(targetRel), 0, data, jneOff + 1, 4);
                data[jneOff + 5] = 0x90;

                string newHex = BitConverter.ToString(data, jneOff, 6).Replace("-", "").ToLowerInvariant();
                Console.WriteLine($"  [OK] {label} suppressed @ VA 0x{jneVa:x8} ({oldHex} -> {newHex})");
            }

            SkipLog("1.txt", "\\1.txt");
            SkipLog("2.txt", "\\2.txt");
            File.WriteAllBytes(dstDll, data);
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
            {
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            }
            foreach (string dir in Directory.GetDirectories(src))
            {
                CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)));
            }
        }

        private static int Read7BitEncodedInt(BinaryReader br)
        {
            int count = 0;
            int shift = 0;
            while (true)
            {
                if (shift >= 35) throw new InvalidDataException("Invalid 7-bit encoded integer in bundle manifest.");
                byte b = br.ReadByte();
                count |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }
            return count;
        }

        private static void ReadExact(Stream s, byte[] buf, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int r = s.Read(buf, offset + total, count - total);
                if (r <= 0) throw new EndOfStreamException();
                total += r;
            }
        }

        private static void CopyExact(Stream src, Stream dst, long count)
        {
            byte[] buf = new byte[65536];
            long remaining = count;
            while (remaining > 0)
            {
                int toRead = (int)Math.Min(buf.Length, remaining);
                int r = src.Read(buf, 0, toRead);
                if (r <= 0) throw new EndOfStreamException();
                dst.Write(buf, 0, r);
                remaining -= r;
            }
        }

        private static int IndexOfBytes(byte[] haystack, int haystackLen, byte[] needle, int start)
        {
            if (needle.Length == 0 || start < 0 || haystackLen - start < needle.Length) return -1;
            int limit = haystackLen - needle.Length;
            byte first = needle[0];
            for (int i = start; i <= limit; i++)
            {
                if (haystack[i] != first) continue;
                bool ok = true;
                for (int j = 1; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok) return i;
            }
            return -1;
        }
    }
}
