using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ArwDeck.Ai;

/// <summary>A loaded model, where it runs, and its first input / chosen output.</summary>
public sealed class OnnxModel : IDisposable
{
    public required InferenceSession Session { get; init; }
    public required string Device { get; init; }
    public bool OnGpu => Device.StartsWith("GPU", StringComparison.Ordinal);

    // DirectML does not allow concurrent Run calls on one session; on the CPU one run already uses several cores.
    readonly Lock _gate = new();

    public IDisposableReadOnlyCollection<DisposableNamedOnnxValue> Run(IReadOnlyCollection<NamedOnnxValue> inputs)
    {
        lock (_gate) return Session.Run(inputs);
    }

    /// <summary>Element type of an input (fp16 exports take and return half floats).</summary>
    public TensorElementType InputType(string name) => Session.InputMetadata[name].ElementDataType;

    public void Dispose() => Session.Dispose();
}

public static class OnnxSessions
{
    /// <summary>
    /// Opens a model on the GPU through DirectML when asked and possible, otherwise on the CPU.
    /// See <see cref="ClipModelOptions.GpuCrashMarker"/> for <paramref name="crashMarker"/>; <paramref name="warmUp"/> runs once on a
    /// new GPU session while the marker is still set, so a driver crash on the first inference is caught too.
    /// </summary>
    public static OnnxModel Open(string path, bool preferGpu, string? crashMarker = null, Action<OnnxModel>? warmUp = null)
    {
        if (preferGpu && GpuAllowed(path, crashMarker))
        {
            try
            {
                if (crashMarker != null) { Directory.CreateDirectory(Path.GetDirectoryName(crashMarker)!); File.WriteAllText(crashMarker, path); }
                using var o = new SessionOptions
                {
                    // Required by the DirectML provider.
                    EnableMemoryPattern = false,
                    ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                    GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                };
                o.AppendExecutionProvider_DML(0);
                var gpu = new OnnxModel { Session = new InferenceSession(path, o), Device = "GPU (DirectML)" };
                try { warmUp?.Invoke(gpu); }
                catch { gpu.Dispose(); throw; }
                if (crashMarker != null) File.Delete(crashMarker);
                return gpu;
            }
            catch (Exception)
            {
                // No D3D12 device, old driver, unsupported op: the CPU still works. A managed failure is not a crash, so clear the marker.
                if (crashMarker != null) try { File.Delete(crashMarker); } catch { }
            }
        }

        using var cpu = new SessionOptions
        {
            // ENABLE_ALL's layer-norm fusion fails to load the fp16 CLIP export on the CPU (ORT 1.24); EXTENDED loads it, same output.
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_EXTENDED,
            IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2), // leave room for decoding and the UI
        };
        return new OnnxModel { Session = new InferenceSession(path, cpu), Device = "CPU" };
    }

    /// <summary>
    /// False for quantized models (DirectML dies natively on their integer ops) and after a GPU start that crashed the process.
    /// </summary>
    public static bool GpuAllowed(string path, string? crashMarker)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (name.Contains("quantized", StringComparison.OrdinalIgnoreCase) || name.Contains("int8", StringComparison.OrdinalIgnoreCase)
            || name.Contains("uint8", StringComparison.OrdinalIgnoreCase) || name.Contains("_q4", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bnb4", StringComparison.OrdinalIgnoreCase))
            return false;
        return crashMarker == null || !File.Exists(crashMarker);
    }

    /// <summary>The named output if the model has it, else its first output.</summary>
    public static string PickOutput(InferenceSession s, string preferred) =>
        s.OutputMetadata.ContainsKey(preferred) ? preferred : s.OutputMetadata.Keys.First();

    /// <summary>Reads a float or fp16 output tensor as floats.</summary>
    public static float[] ReadFloats(DisposableNamedOnnxValue v) => v.Value switch
    {
        Tensor<float> f => f.ToArray(),
        Tensor<Float16> h => h.Select(x => (float)x).ToArray(),
        _ => throw new NotSupportedException($"Output '{v.Name}' has an unsupported element type."),
    };

    /// <summary>Wraps floats as a model input of the model's element type.</summary>
    public static NamedOnnxValue FloatInput(OnnxModel m, string name, float[] data, int[] shape) =>
        m.InputType(name) == TensorElementType.Float16
            ? NamedOnnxValue.CreateFromTensor(name, new DenseTensor<Float16>(data.Select(x => (Float16)x).ToArray(), shape))
            : NamedOnnxValue.CreateFromTensor(name, new DenseTensor<float>(data, shape));
}
