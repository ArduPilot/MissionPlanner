using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MissionPlanner.Utilities;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Org.BouncyCastle.Crypto.Digests;

namespace MissionPlanner
{
    public static class CodeGenRoslyn
    {
        public static string lasterror = "";

        public static string CachePath = Settings.GetDataDirectory() + "plugins" + Path.DirectorySeparatorChar;

        // compiled plugins are cached per Mission Planner build: the cache folder is shared by every
        // install and version, and a plugin compiled against another build can call members this one
        // no longer has (MissingMethodException when that code runs)
        static readonly string BuildId = (Assembly.GetEntryAssembly() ?? typeof(CodeGenRoslyn).Assembly)
            .ManifestModule.ModuleVersionId.ToString();

        public static Assembly BuildCode(string filepath)
        {
            try
            {
                Directory.CreateDirectory(CachePath);
            }
            catch
            {
            }

            var md5hash = "";
            lasterror = "";
            var filecontents = File.ReadAllText(filepath, Encoding.UTF8);
            {
                var bytes = (filecontents + BuildId).Select(a => (byte) a).ToArray();
                var md5 = new MD5Digest();
                md5.BlockUpdate(bytes, 0, bytes.Length);
                var result = new byte[md5.GetDigestSize()];
                md5.DoFinal(result, 0);
                md5hash = BitConverter.ToString(result).Replace("-", "").ToLower();

                if (File.Exists(Path.Combine(CachePath, md5hash + ".dll")) && File.Exists(Path.Combine(CachePath, md5hash + ".pdb")))
                {
                    // load the cached version; a damaged cache entry is removed and the plugin recompiled
                    try
                    {
                        return Assembly.Load(File.ReadAllBytes(Path.Combine(CachePath, md5hash + ".dll")),
                            File.ReadAllBytes(Path.Combine(CachePath, md5hash + ".pdb")));
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("CodeGenRoslyn " + Path.GetFileName(filepath) + ": cached build failed to load, recompiling: " + ex.Message);
                        try
                        {
                            File.Delete(Path.Combine(CachePath, md5hash + ".dll"));
                            File.Delete(Path.Combine(CachePath, md5hash + ".pdb"));
                        }
                        catch
                        {
                        }
                    }
                }
            }
            var syntaxTree =
                CSharpSyntaxTree.ParseText(filecontents, path: filepath,
                    encoding: Encoding.UTF8);
            var assemblyName = Path.GetFileNameWithoutExtension(filepath); //Guid.NewGuid().ToString();

            var refs = AppDomain.CurrentDomain.GetAssemblies();
            var refFiles = refs.Where(a =>
                    !a.IsDynamic && !a.FullName.Contains("MissionPlanner.Drawing"))
                .Select(a => a.Location);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                refFiles = refs.Where(a => !a.IsDynamic).Select(a => a.Location);
            var refmeta = refFiles.Select(a =>
            {
                try
                {
                    if (a == "" || !File.Exists(a))
                        return null;
                    return AssemblyMetadata.CreateFromFile(a).GetReference();
                }
                catch
                {
                    return null;
                }
            }).Where(a => a != null).ToArray();

            CSharpCompilation compilation = CSharpCompilation.Create(
                assemblyName,
                new[] {syntaxTree}, refmeta,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            using (var dllStream = new MemoryStream())
            using (var pdbStream = new MemoryStream())
            {
                var emitResult = compilation.Emit(dllStream, pdbStream);
                if (!emitResult.Success)
                {
                    // emitResult.Diagnostics
                    emitResult.Diagnostics.ForEach(a => Console.WriteLine("CodeGenRoslyn " + Path.GetFileName(filepath) + ": {0}", a.ToString()));
                    lasterror = emitResult.Diagnostics.Aggregate("", (a, b) => a + b.ToString()+"\n");
                }
                else
                {
                    try
                    {
                        File.WriteAllBytes(Path.Combine(CachePath, md5hash + ".dll"), dllStream.ToArray());
                        File.WriteAllBytes(Path.Combine(CachePath, md5hash + ".pdb"), pdbStream.ToArray());
                    }
                    catch
                    {
                    }

                    return Assembly.Load(dllStream.ToArray(), pdbStream.ToArray());
                }

                return null;
            }
        }
    }
}