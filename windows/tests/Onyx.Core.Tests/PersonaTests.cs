using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class PersonaTests
{
    [Fact]
    public void TheButlerHasHisOwnMannerAndTheSameBounds()
    {
        var voice = Persona.Voice(Humour.Butler);
        Assert.Contains("butler", voice); Assert.Contains("no wit at all, plain and kind", voice); Assert.Contains("Only what you say to the owner has this voice", voice);
        Assert.Contains("butler", Prompt.Instructions([], Humour.Butler)); Assert.Contains("butler", Persona.Aside(Humour.Butler)); Assert.Contains("butler", Duo.Instructions(false, Humour.Butler));
        foreach (var other in new[] { Humour.Calm, Humour.Witty, Humour.Unhinged }) Assert.DoesNotContain("butler", Prompt.Instructions([], other) + Persona.Aside(other) + Duo.Instructions(false, other));
        // Mega is another man with a temper of his own.
        Assert.DoesNotContain("butler", Duo.Instructions(true, Humour.Butler));
    }
}
