namespace Nexora.Models.Interfaces;

public interface ITracker
{
    bool Active { get; set; }
    string? CreatedBy { get; set; }
    string? UpdatedBy { get; set; }
    DateTime CreatedAt { get; set; }
    DateTime UpdatedAt { get; set; }
}
