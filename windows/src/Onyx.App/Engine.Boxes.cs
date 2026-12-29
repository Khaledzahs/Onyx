using Onyx.Core;

namespace Onyx.App;

internal sealed partial class Engine
{
    /// <summary>Where a click lands on the control: its middle, else the first of four places around it that shows. A button of its own that lies there is another control.</summary>
    private async Task<(PointD At, Screen.Hit Hit)> Bare(Item it, RectD r, Front front, CancellationToken token)
    {
        PointD At(double x, double y) => new(r.X + r.Width * x, r.Y + r.Height * y);
        return await Task.Run(() =>
        {
            var middle = (At: At(0.5, 0.5), Hit: desk.HitTest(it, At(0.5, 0.5), front));
            if (middle.Hit is Screen.Hit.Clear or Screen.Hit.Inside) return (middle.At, Screen.Hit.Clear);
            foreach (var at in new[] { At(0.2, 0.5), At(0.8, 0.5), At(0.5, 0.2), At(0.5, 0.8) })
                if (desk.HitTest(it, at, front) == Screen.Hit.Clear && desk.Under(at, front) is { } on && ((on.Role, on.Label) == (it.Target.Role, it.Target.Label)
                    // Its own words or its picture, and no "Remove" that does something else.
                    || !Clickable(on.Role) && it.Target.Label.Contains(on.Label, StringComparison.Ordinal))) return (at, Screen.Hit.Clear);
            return middle;
        }, token);
    }
}
