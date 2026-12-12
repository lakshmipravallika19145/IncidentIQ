using IncidentIQ.Domain;

namespace IncidentIQ.Monitoring;

public static class IncidentWorkflow
{
    private static readonly Dictionary<IncidentStatus, IncidentStatus[]> Allowed = new()
    {
        [IncidentStatus.Open] = [IncidentStatus.Acknowledged, IncidentStatus.Investigating, IncidentStatus.Resolved],
        [IncidentStatus.Acknowledged] = [IncidentStatus.Investigating, IncidentStatus.Resolved],
        [IncidentStatus.Investigating] = [IncidentStatus.Acknowledged, IncidentStatus.Resolved],
        [IncidentStatus.Resolved] = [IncidentStatus.Closed, IncidentStatus.Investigating],
        [IncidentStatus.Closed] = [],
    };

    public static bool CanTransition(IncidentStatus from, IncidentStatus to) =>
        from == to || Allowed[from].Contains(to);

    public static bool IsActive(IncidentStatus status) => status is not (IncidentStatus.Resolved or IncidentStatus.Closed);
}
