using System.Data;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nexora.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;

namespace Nexora.Data.SeedData;

public static class AccountProvisioning
{
    public static async Task<(SeedAccount? Admin, SeedAccount? Customer)> ValidateAsync(UserManager<ApplicationUser> users, Seed seed, bool administratorOnly, CancellationToken cancellationToken = default)
    {
        List<(string Field, string Code, string Description)> errors = [];
        SeedAccount? admin = await ValidateAccountAsync(users, seed.AdminUser, staff: true, required: administratorOnly,
            errors, cancellationToken);
        SeedAccount? customer = administratorOnly ? null : await ValidateAccountAsync(users, seed.CustomerUser, staff: false,
            required: false, errors, cancellationToken);

        if (admin is not null && customer is not null)
        {
            if (!string.IsNullOrWhiteSpace(admin.UserName) && users.NormalizeName(admin.UserName) == users.NormalizeName(customer.UserName))
            {
                errors.Add(("Seed:CustomerUser:UserName", "DuplicateUserName", "The initial accounts require distinct usernames."));
            }

            if (!string.IsNullOrWhiteSpace(admin.Email) && users.NormalizeEmail(admin.Email) == users.NormalizeEmail(customer.Email))
            {
                errors.Add(("Seed:CustomerUser:Email", "DuplicateEmail", "The initial accounts require distinct email addresses."));
            }
        }

        if (errors.Count > 0)
        {
            throw new AccountProvisioningValidationException(errors);
        }

        return (admin, customer);
    }

    public static async Task ProvisionAsync(NexoraDbContext context, UserManager<ApplicationUser> users,
        (SeedAccount? Admin, SeedAccount? Customer) accounts, CancellationToken cancellationToken = default)
    {
        (SeedAccount? admin, SeedAccount? customer) = accounts;
        if (customer is not null)
        {
            throw new AccountProvisioningValidationException([("Seed:CustomerUser", "OrganisationMembershipRequired",
                "Customer provisioning requires an existing organisation context.")]);
        }

        if (admin is null && customer is null)
        {
            return;
        }

        IExecutionStrategy strategy = context.Database.CreateExecutionStrategy();
        try
        {
            await strategy.ExecuteAsync(async token =>
            {
                context.ChangeTracker.Clear();
                context.InvalidateAuditOriginalValues();
                await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
                if (context.Database.IsSqlServer())
                {
                    await SeedApplicationData.AcquireSeedLock(context, token);
                }

                if (admin is not null)
                {
                    await CreateUser(context, users, admin, staff: true, token);
                }

                await transaction.CommitAsync(token);
            }, cancellationToken);
        }
        catch
        {
            context.ChangeTracker.Clear();
            context.InvalidateAuditOriginalValues();
            throw;
        }
    }

    private static async Task<SeedAccount?> ValidateAccountAsync(UserManager<ApplicationUser> users,
        SeedAccount? account, bool staff, bool required, List<(string Field, string Code, string Description)> errors,
        CancellationToken cancellationToken)
    {
        if (!required && (account is null || (string.IsNullOrEmpty(account.UserName)
            && string.IsNullOrEmpty(account.Email) && string.IsNullOrEmpty(account.Password))))
        {
            return null;
        }

        if (!staff)
        {
            errors.Add(("Seed:CustomerUser", "OrganisationMembershipRequired",
                "Use organisation registration to create a Customer with a valid organisation membership."));
            return null;
        }

        account ??= new SeedAccount();
        string section = staff ? "Seed:AdminUser" : "Seed:CustomerUser";
        string roleCode = SeedingConstants.Roles.SuperAdminCode;
        string roleName = SeedingConstants.Roles.SuperAdminName;
        string typeCode = staff ? SeedingConstants.UserTypes.StaffCode : SeedingConstants.UserTypes.CustomerCode;

        bool validName = !string.IsNullOrWhiteSpace(account.UserName) && account.UserName.Length <= 256;
        string? allowedCharacters = users.Options.User.AllowedUserNameCharacters;
        if (validName && !string.IsNullOrEmpty(allowedCharacters)
            && account.UserName!.Any(character => !allowedCharacters.Contains(character)))
        {
            errors.Add(($"{section}:UserName", "InvalidUserName", "The username contains disallowed characters."));
        }

        bool validEmail = !string.IsNullOrWhiteSpace(account.Email) && account.Email.Length <= 256
            && MailAddress.TryCreate(account.Email, out MailAddress? email) && email.Address == account.Email;
        if (!validName)
        {
            errors.Add(($"{section}:UserName", "InvalidUserName", "A username of 1–256 characters is required."));
        }

        if (!validEmail)
        {
            errors.Add(($"{section}:Email", "InvalidEmail", "A valid email address of at most 256 characters is required."));
        }

        if (!string.Equals(account.Role, roleCode, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(account.Role, roleName, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(($"{section}:Role", "InvalidRole", $"The role must be {roleCode}."));
        }

        if (!string.Equals(account.UserType, typeCode, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(($"{section}:UserType", "InvalidUserType", $"The user type must be {typeCode}."));
        }

        ApplicationUser candidate = new() { UserName = account.UserName, Email = account.Email };
        if (string.IsNullOrWhiteSpace(account.Password))
        {
            errors.Add(($"{section}:Password", "RequiredPassword", "A password is required."));
        }
        else
        {
            foreach (IPasswordValidator<ApplicationUser> validator in users.PasswordValidators)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddIdentityErrors(errors, section, await validator.ValidateAsync(users, candidate, account.Password), "Password");
            }
        }

        return account;
    }

    private static async Task CreateUser(NexoraDbContext context, UserManager<ApplicationUser> users, SeedAccount account,
        bool staff, CancellationToken cancellationToken)
    {
        string roleCode = SeedingConstants.Roles.SuperAdminCode;
        string typeCode = staff ? SeedingConstants.UserTypes.StaffCode : SeedingConstants.UserTypes.CustomerCode;
        ApplicationRole role = await context.Roles.SingleAsync(role => role.Code == roleCode && role.Active
            && role.IsSystemDefined && role.RoleType.Code == SeedingConstants.RoleTypes.PlatformCode, cancellationToken);
        long userTypeId = await context.UserTypes.Where(type => type.Code == typeCode && type.Active && type.IsSystemDefined)
            .Select(type => type.Id).SingleAsync(cancellationToken);
        string? normalizedName = users.NormalizeName(account.UserName);
        string? normalizedEmail = users.NormalizeEmail(account.Email);
        List<ApplicationUser> matching = await context.Users.AsNoTracking()
            .Where(user => user.NormalizedUserName == normalizedName || user.NormalizedEmail == normalizedEmail)
            .Include(user => user.Staff).Include(user => user.Customer).Include(user => user.UserRoles)
            .OrderBy(user => user.Id).Take(2).ToListAsync(cancellationToken);

        if (matching.Count > 0)
        {
            if (matching.Count == 1 && matching[0] is ApplicationUser existing
                && existing.NormalizedUserName == normalizedName && existing.NormalizedEmail == normalizedEmail
                && existing.Active && existing.UserTypeId == userTypeId && existing.UserRoles.Any(link => link.RoleId == role.Id && link.Active)
                && (staff ? existing.Staff?.Active == true && existing.Customer is null
                    : existing.Customer?.Active == true && existing.Staff is null))
            {
                return;
            }

            throw new AccountProvisioningValidationException([(staff ? "Seed:AdminUser:UserName" : "Seed:CustomerUser:UserName",
                "AccountConflict", "The configured identity conflicts with an existing account.")]);
        }

        if (staff && await context.UserRoles.AnyAsync(link => link.RoleId == role.Id, cancellationToken))
        {
            throw new AccountProvisioningValidationException([("Seed:AdminUser:Role", "SuperAdminExists",
                "An initial Super Admin assignment already exists.")]);
        }

        ApplicationUser user = new() { UserName = account.UserName, Email = account.Email, UserTypeId = userTypeId };
        if (staff)
        {
            user.Staff = new Staff();
        }
        else
        {
            user.Customer = new Customer();
        }

        user.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id });
        cancellationToken.ThrowIfCancellationRequested();
        IdentityResult creation = await users.CreateAsync(user, account.Password!);
        if (!creation.Succeeded)
        {
            throw IdentityFailure(staff, creation, "UserName");
        }

    }

    private static AccountProvisioningValidationException IdentityFailure(bool staff, IdentityResult result, string defaultField)
    {
        List<(string Field, string Code, string Description)> errors = [];
        string section = staff ? "Seed:AdminUser" : "Seed:CustomerUser";
        AddIdentityErrors(errors, section, result, defaultField);
        return new AccountProvisioningValidationException(errors);
    }

    private static void AddIdentityErrors(List<(string Field, string Code, string Description)> errors, string section,
        IdentityResult result, string defaultField)
    {
        if (result.Succeeded)
        {
            return;
        }

        int initialCount = errors.Count;
        // Validator messages and custom codes can contain input values. Use fixed text for known codes.
        foreach (IdentityError error in result.Errors)
        {
            (string field, string code, string description) = error.Code switch
            {
                nameof(IdentityErrorDescriber.InvalidUserName) => ("UserName", nameof(IdentityErrorDescriber.InvalidUserName), "The username is empty or contains disallowed characters."),
                nameof(IdentityErrorDescriber.InvalidEmail) => ("Email", nameof(IdentityErrorDescriber.InvalidEmail), "The email address is invalid."),
                nameof(IdentityErrorDescriber.DuplicateUserName) => ("UserName", nameof(IdentityErrorDescriber.DuplicateUserName), "The username is already in use."),
                nameof(IdentityErrorDescriber.DuplicateEmail) => ("Email", nameof(IdentityErrorDescriber.DuplicateEmail), "The email address is already in use."),
                nameof(IdentityErrorDescriber.PasswordTooShort) => ("Password", nameof(IdentityErrorDescriber.PasswordTooShort), "The password is shorter than the configured minimum."),
                nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => ("Password", nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars), "The password has too few distinct characters."),
                nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric) => ("Password", nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric), "The password requires a non-alphanumeric character."),
                nameof(IdentityErrorDescriber.PasswordRequiresDigit) => ("Password", nameof(IdentityErrorDescriber.PasswordRequiresDigit), "The password requires a digit."),
                nameof(IdentityErrorDescriber.PasswordRequiresLower) => ("Password", nameof(IdentityErrorDescriber.PasswordRequiresLower), "The password requires a lowercase letter."),
                nameof(IdentityErrorDescriber.PasswordRequiresUpper) => ("Password", nameof(IdentityErrorDescriber.PasswordRequiresUpper), "The password requires an uppercase letter."),
                nameof(IdentityErrorDescriber.UserAlreadyInRole) => ("Role", nameof(IdentityErrorDescriber.UserAlreadyInRole), "The account already has the role."),
                nameof(IdentityErrorDescriber.InvalidRoleName) => ("Role", nameof(IdentityErrorDescriber.InvalidRoleName), "The role name is invalid."),
                nameof(IdentityErrorDescriber.ConcurrencyFailure) => (defaultField, nameof(IdentityErrorDescriber.ConcurrencyFailure), "The account changed during the operation."),
                nameof(IdentityErrorDescriber.DefaultError) => (defaultField, nameof(IdentityErrorDescriber.DefaultError), "Identity could not complete the operation."),
                _ => (defaultField, "UnrecognisedIdentityError", "A validator returned an unrecognised error.")
            };
            errors.Add(($"{section}:{field}", code, description));
        }

        if (errors.Count == initialCount)
        {
            errors.Add(($"{section}:{defaultField}", "DefaultError", "Identity could not complete the operation."));
        }
    }
}
