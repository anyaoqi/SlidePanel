using System;

namespace SlidePanel.Interaction;

// Position is expressed as the fraction of the full window width currently revealed.
internal sealed class PanelMotion
{
    private double start;
    private double initialVelocity;
    private double startedAt;
    private double duration;

    public double Target { get; private set; }
    public bool IsMoving => duration > 0;

    public double Advance(double now) => Sample(now).Position;

    public void Retarget(bool show, double now, double durationSeconds)
    {
        var sample = Sample(now);
        start = sample.Position;
        Target = show ? 1 : 0;
        startedAt = now;
        duration = durationSeconds;
        initialVelocity = sample.Velocity;
    }

    private (double Position, double Velocity) Sample(double now)
    {
        if (!IsMoving)
            return (Target, 0);

        double t = Math.Clamp((now - startedAt) / duration, 0, 1);
        if (t >= 1)
        {
            duration = 0;
            return (Target, 0);
        }

        double delta = Target - start;
        double tangent = initialVelocity * duration;
        if (Target == 1 && start == 0 && initialVelocity == 0)
        {
            // Gather speed near the edge, then spend most of the travel slowing down.
            double progress = t * t * (10 + t * (-20 + t * (15 - 4 * t)));
            return (progress, 20 * t * Math.Pow(1 - t, 3) / duration);
        }

        double position = start + delta * t * t * (3 - 2 * t) + tangent * t * (1 - t) * (1 - t);
        double velocity = (6 * delta * t * (1 - t) + tangent * (1 - t) * (1 - 3 * t)) / duration;
        if (position is < 0 or > 1)
            return (Math.Clamp(position, 0, 1), 0);

        return (position, velocity);
    }
}
