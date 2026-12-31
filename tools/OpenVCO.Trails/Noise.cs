namespace OpenVCO.Trails;

/// <summary>Smooth noise and dice that give the same for the same seed on every machine.</summary>
sealed class Noise(int seed)
{
    static uint Mix(uint h) { h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; return h ^ h >> 16; }
    float At(int x, int z, int salt) => Mix((uint)(x * 374761393 + z * 668265263 + salt * 1442695041 + seed * 144665)) / 4294967296f;

    /// <summary>-1 .. 1, one hill about every "size" metres.</summary>
    public float Value(float x, float z, float size, int salt = 0)
    {
        x /= size; z /= size; int x0 = (int)MathF.Floor(x), z0 = (int)MathF.Floor(z); float u = x - x0, v = z - z0;
        u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
        float a = At(x0, z0, salt), b = At(x0 + 1, z0, salt), c = At(x0, z0 + 1, salt), d = At(x0 + 1, z0 + 1, salt);
        return (a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v) * 2 - 1;
    }

    public float Rough(float x, float z, float size, int salt = 0) => (Value(x, z, size, salt) * 4 + Value(x + 31, z - 17, size / 2, salt + 1) * 2 + Value(x - 11, z + 53, size / 4, salt + 2)) / 7;

    uint _state = Mix((uint)seed * 2654435761 + 1);
    public float Next() { _state = _state * 1664525 + 1013904223; return Mix(_state) / 4294967296f; }
    public float Next(float a, float b) => a + (b - a) * Next();
}
