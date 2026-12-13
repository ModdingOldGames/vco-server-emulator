namespace OpenVCO.Bots
{
    /// <summary>A brain that plays a persona; BotRunner copies it to <see cref="BotContext.Persona"/>.</summary>
    public interface IPersonaBrain : IBotBrain
    {
        Personas.Persona Persona { get; }
    }
}
