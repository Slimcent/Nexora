using Nexora.Data.Infrastructure.Auditing;

namespace Nexora.Data.Interfaces;

public interface IAuditMetadataProvider
{
    AuditMetadata GetMetadata();
}