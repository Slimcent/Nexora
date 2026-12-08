namespace Nexora.Data.SeedData;

public sealed class AccountProvisioningValidationException : InvalidOperationException
{
    internal AccountProvisioningValidationException(IReadOnlyList<(string Field, string Code, string Description)> errors)
        : base("Initial account provisioning validation failed.")
    {
        Errors = Array.AsReadOnly(errors.Distinct().ToArray());
    }

    public IReadOnlyList<(string Field, string Code, string Description)> Errors { get; }
}