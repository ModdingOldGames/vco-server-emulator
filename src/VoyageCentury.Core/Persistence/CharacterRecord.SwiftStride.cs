namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>Swift Stride is switched on (ClientSession.SwiftStride.cs): a toggle set once stays set, also over a login.</summary>
    public bool SwiftStride { get; set; }
}
