namespace LifeVerse.Shared.Building;

/// <summary>
/// How much the island spends on a physical body by how far it is from the people: the poses of near bodies go ten times a second, of middling ones three times,
/// of far ones once; and a body no one is near stops being simulated until someone comes back. Numbers in metres and seconds.
/// </summary>
public static class PhysicsLod
{
    public const float Near = 40f, Middle = 100f;
    public const double NearEvery = .1, MiddleEvery = .3, FarEvery = 1.0;

    /// <summary>Beyond this from every person a body is frozen where it is (it keeps its speed for when someone returns); it wakes again <see cref="Margin"/> sooner, so one standing on the border does not flicker.</summary>
    public const float SimulationDistance = 160f, Margin = 20f;

    /// <summary>The least time between two poses sent to somebody who is <paramref name="distance"/> metres from the body.</summary>
    public static double IntervalAt(float distance) => distance <= Near ? NearEvery : distance <= Middle ? MiddleEvery : FarEvery;

    /// <summary>Whether a body at this distance from the nearest person is simulated, given whether it was until now.</summary>
    public static bool Simulated(float nearest, bool was) => was ? nearest <= SimulationDistance : nearest <= SimulationDistance - Margin;
}
