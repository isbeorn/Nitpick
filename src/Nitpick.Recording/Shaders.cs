using System.Collections.Concurrent;
using Vortice.D3DCompiler;

namespace Nitpick.Recording;

/// <summary>Compiles the HLSL files that are embedded in this library, each entry point once per process.</summary>
internal static class Shaders
{
    private static readonly ConcurrentDictionary<(string File, string Entry, string Profile), ReadOnlyMemory<byte>> Compiled = new();

    internal static ReadOnlyMemory<byte> Compile(string file, string entry, string profile) =>
        Compiled.GetOrAdd((file, entry, profile), static key =>
        {
            using Stream stream = typeof(Shaders).Assembly.GetManifestResourceStream(key.File)!;
            using var reader = new StreamReader(stream);
            return Compiler.Compile(
                reader.ReadToEnd(), key.Entry, key.File, key.Profile, ShaderFlags.OptimizationLevel3, EffectFlags.None);
        });
}
