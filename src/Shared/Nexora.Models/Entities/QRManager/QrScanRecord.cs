namespace Nexora.Models.Entities.QRManager;

public class QrScanRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string QrCodeId { get; set; } = string.Empty;
    public DateTimeOffset ScannedAt { get; set; }
    public QrCode QrCode { get; set; } = null!;
}