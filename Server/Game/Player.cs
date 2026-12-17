namespace Server.Game;

internal sealed class Player(string nickname, string connectionId)
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string SessionToken { get; } =
        System.Security.Cryptography.RandomNumberGenerator.GetHexString(32);
    public string Nickname { get; } = nickname;

    /// <summary>目前的連線；斷線時為 null。</summary>
    public string? ConnectionId { get; set; } = connectionId;
    public DateTimeOffset? DisconnectedAt { get; set; }

    public string? SubmittedName { get; set; }
    public string? AssignedName { get; set; }
    public bool IsFinished { get; set; }
    public int? Rank { get; set; }
}
