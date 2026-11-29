namespace Tomatime.Api.Models;

/// <summary>
/// Represents a session in the application.
/// </summary>
public class Session
{
    /// <summary>
    /// Gets or sets the unique identifier for the session.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Gets or sets the user ID associated with the session.
    /// </summary>
    public int UserId { get; set; }

    /// <summary>
    /// Gets or sets the planned start time of the session.
    /// </summary>
    public DateTime PlannedStartTime { get; set; }

    /// <summary>
    /// Gets or sets the actual start time of the session, if applicable.
    /// </summary>
    public DateTime? ActualStartTime { get; set; }

    /// <summary>
    /// Gets or sets the timestamp of the last activity during the session.
    /// </summary>
    public DateTime? LastActivityAt { get; set; }

    /// <summary>
    /// Gets or sets the timestamp when the session ended.
    /// </summary>
    public DateTime? EndedAt { get; set; }

    /// <summary>
    /// Gets or sets the break extensions applied during the session.
    /// </summary>
    public int[] BreakExtensions { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether a stored break was applied during the session.
    /// </summary>
    public bool StoredBreakApplied { get; set; }

    /// <summary>
    /// Gets or sets the planned duration of the session in minutes.
    /// </summary>
    public int Duration { get; set; }

    /// <summary>
    /// Gets or sets the status of the session.
    /// </summary>
    public SessionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the number of pomos earned during the session.
    /// </summary>
    public int PomosEarned { get; set; }

}