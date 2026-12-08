namespace Nexora.Models.Entities.Shared;

public class SeedHistory
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int Version { get; set; }
    public DateTime CompletedAt { get; set; }
}