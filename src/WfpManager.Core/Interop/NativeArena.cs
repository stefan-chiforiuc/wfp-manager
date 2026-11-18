using System.Runtime.InteropServices;

namespace WfpManager.Core.Interop;

/// <summary>
/// Owns every unmanaged allocation needed to build a native WFP structure graph
/// (FWPM_FILTER0 with its conditions, blobs, strings...). Everything is freed on dispose.
/// </summary>
internal sealed unsafe class NativeArena : IDisposable
{
    private readonly List<nint> _allocations = [];
    private bool _disposed;

    public T* Alloc<T>(int count = 1) where T : unmanaged
        => (T*)AllocBytes((nuint)(sizeof(T) * Math.Max(count, 1)));

    public void* AllocBytes(nuint size)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var p = NativeMemory.AllocZeroed(size == 0 ? 1 : size);
        _allocations.Add((nint)p);
        return p;
    }

    public char* String(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var p = (char*)AllocBytes((nuint)(value.Length + 1) * sizeof(char));
        value.AsSpan().CopyTo(new Span<char>(p, value.Length));
        p[value.Length] = '\0';
        return p;
    }

    public byte* Bytes(ReadOnlySpan<byte> data)
    {
        var p = (byte*)AllocBytes((nuint)data.Length);
        data.CopyTo(new Span<byte>(p, data.Length));
        return p;
    }

    public Guid* Guid(Guid value)
    {
        var p = Alloc<Guid>();
        *p = value;
        return p;
    }

    public T* Value<T>(T value) where T : unmanaged
    {
        var p = Alloc<T>();
        *p = value;
        return p;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var p in _allocations)
        {
            NativeMemory.Free((void*)p);
        }

        _allocations.Clear();
    }
}
