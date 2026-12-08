using System;
using CS2Prototype.Core;
using UnityEngine;

/// <summary>Deterministic sample-driven checks. Does not load a scene, move an actor or modify preferences.</summary>
public static class MovementTrainingTests
{
    public static int RunAll()
    {
        int checks = 0;
        void Check(bool valid, string name)
        {
            if (!valid) throw new InvalidOperationException("[MovementTrainingTests] " + name);
            checks++;
        }
        bool Near(float a, float b) => Mathf.Abs(a - b) < .002f;

        var counter = new MovementTrainingMetrics();
        Check(counter.Begin(MovementTrainingDrill.CounterStrafe, Vector3.zero, Vector3.zero, Vector3.zero, 2f, 0), "Counter-strafe starts from explicit samples");
        counter.Sample(new Vector3(.4f, 0, 0), 4f, true, 1f, Vector3.right, Vector3.forward, .1);
        counter.Sample(new Vector3(.72f, 0, 0), 3.2f, true, .4f, Vector3.left, Vector3.forward, .2);
        Check(counter.Phase == MovementTrainingPhase.Brake && !counter.HasBrakeMeasurement, "Opposing input begins braking, not a fabricated result");
        counter.Sample(new Vector3(.87f, 0, 0), 1.5f, true, 0f, Vector3.left, Vector3.forward, .3);
        Check(counter.Phase == MovementTrainingPhase.Finished && counter.ObjectiveMet && Near(counter.BrakeMilliseconds, 100f), "Measures 100 ms from observed reversal to movement accuracy");
        Check(Near(counter.Distance, .87f) && Near(counter.PeakSpeed, 4f), "Distance and peak come from the actual input samples");
        counter.Sample(new Vector3(5, 0, 0), 100, true, 0, Vector3.left, Vector3.forward, .4);
        Check(Near(counter.PeakSpeed, 4f), "Finished attempt is immutable until restart");

        Check(counter.Begin(MovementTrainingDrill.CounterStrafe, Vector3.zero, Vector3.zero, Vector3.zero, 2f, 1), "A restart clears previous attempt");
        counter.Sample(new Vector3(.4f, 0, 0), 4, true, 1, Vector3.right, Vector3.forward, 1.1);
        counter.Sample(new Vector3(.5f, 0, 0), 0, true, 0, Vector3.zero, Vector3.forward, 1.2);
        Check(!counter.HasBrakeMeasurement && counter.Phase == MovementTrainingPhase.Accelerate, "Key release alone is not reported as an observed counter-command");
        counter.Sample(new Vector3(float.NaN, 0, 0), 3, true, 1, Vector3.left, Vector3.forward, 1.3);
        Check(Near(counter.Distance, .5f), "Non-finite position cannot enter measured distance");
        counter.Cancel("menu");
        Check(counter.Phase == MovementTrainingPhase.Cancelled && !counter.ObjectiveMet, "A modal cancellation does not award a successful attempt");

        var corner = new MovementTrainingMetrics();
        var bend = new Vector3(3, 0, 0);
        var end = new Vector3(3, 0, 4);
        Check(corner.Begin(MovementTrainingDrill.CornerEntry, Vector3.zero, bend, end, 2, 0), "Valid corner route starts");
        corner.Sample(end, 0, true, 0, Vector3.forward, Vector3.forward, 1);
        Check(corner.Phase == MovementTrainingPhase.Route && !corner.PassedCorner, "Finish cannot bypass the corner checkpoint");
        corner.Begin(MovementTrainingDrill.CornerEntry, Vector3.zero, bend, end, 2, 0);
        corner.Sample(bend, 3, true, .5f, Vector3.forward, Vector3.forward, 1);
        Check(corner.PassedCorner && Near(corner.CornerSeconds, 1) && Near(corner.EntryAngle, 0), "Records the corner split and view-to-exit angle");
        corner.Sample(end, 3, true, .5f, Vector3.forward, Vector3.forward, 1.8);
        Check(corner.Phase == MovementTrainingPhase.Route, "Corner exercise requires braking at arrival");
        corner.Sample(end, 0, true, 0, Vector3.zero, Vector3.forward, 2);
        Check(corner.ObjectiveMet && Near(corner.Distance, 7) && Near(corner.Elapsed, 2) && Near(corner.AverageSpeed, 3.5f), "Corner result uses path distance and measured time");
        corner.Begin(MovementTrainingDrill.CornerEntry, Vector3.zero, bend, end, 2, 0);
        corner.Sample(bend, 3, true, .5f, Vector3.forward, Vector3.back, 1);
        corner.Sample(end, 0, true, 0, Vector3.zero, Vector3.forward, 2);
        Check(corner.Phase == MovementTrainingPhase.Finished && !corner.ObjectiveMet && Near(corner.EntryAngle, 180), "Wrong view direction is measured and does not pass the 20-degree objective");
        Check(!MovementTrainingMetrics.AtGate(new Vector3(3, 5, 4), end), "Stacked floors do not share a checkpoint");

        var speed = new MovementTrainingMetrics();
        Check(!speed.Begin(MovementTrainingDrill.SpeedRoute, Vector3.zero, Vector3.zero, Vector3.one, 2, 0), "Too-short speed route is rejected");
        Check(speed.Begin(MovementTrainingDrill.SpeedRoute, Vector3.zero, Vector3.zero, new Vector3(4, 0, 0), 2, 0), "Speed route accepts valid markers");
        speed.Sample(new Vector3(1, 0, 0), 2, true, 1, Vector3.right, Vector3.right, .5);
        speed.Sample(new Vector3(3.9f, 0, 0), 2, true, 1, Vector3.right, Vector3.right, 2);
        Check(speed.ObjectiveMet && Near(speed.Elapsed, 2) && Near(speed.Distance, 3.9f) && Near(speed.AverageSpeed, 1.95f), "Speed exercise reports measured values, not nominal run speed");
        speed.Begin(MovementTrainingDrill.SpeedRoute, Vector3.zero, Vector3.zero, new Vector3(4, 0, 0), 2, 0);
        speed.Sample(Vector3.zero, 0, true, 0, Vector3.zero, Vector3.forward, 46);
        Check(speed.Phase == MovementTrainingPhase.Cancelled && !speed.ObjectiveMet, "Idle timeout produces no fabricated finish time");
        return checks;
    }
}
