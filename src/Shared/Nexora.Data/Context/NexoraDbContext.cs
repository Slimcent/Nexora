using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Infrastructure.Tracking;
using Nexora.Data.Interfaces;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.Payments;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.Shared;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Data.Context;

public class NexoraDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string, ApplicationUserClaim, ApplicationUserRole, IdentityUserLogin<string>, ApplicationRoleClaim, IdentityUserToken<string>>
{
    private readonly ICurrentUser? _currentUser;
    private readonly TimeProvider _timeProvider;

    public NexoraDbContext(DbContextOptions<NexoraDbContext> options, ICurrentUser? currentUser = null, TimeProvider? timeProvider = null) : base(options)
    {
        _currentUser = currentUser;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public DbSet<UserType> UserTypes => Set<UserType>();
    public DbSet<RoleType> RoleTypes => Set<RoleType>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Organisation> Organisations => Set<Organisation>();
    public DbSet<OrganisationMembership> OrganisationMemberships => Set<OrganisationMembership>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<OrganisationUserPermission> OrganisationUserPermissions => Set<OrganisationUserPermission>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Feature> Features => Set<Feature>();
    public DbSet<PlanEntitlement> PlanEntitlements => Set<PlanEntitlement>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionStatus> SubscriptionStatuses => Set<SubscriptionStatus>();
    public DbSet<SubscriptionChange> SubscriptionChanges => Set<SubscriptionChange>();

    public DbSet<QrCode> QrCodes => Set<QrCode>();
    public DbSet<QrCodeType> QrCodeTypes => Set<QrCodeType>();
    public DbSet<OrganisationQrUsage> OrganisationQrUsages => Set<OrganisationQrUsage>();
    public DbSet<QrScanRecord> QrScanRecords => Set<QrScanRecord>();

    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceStatus> InvoiceStatuses => Set<InvoiceStatus>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentStatus> PaymentStatuses => Set<PaymentStatus>();

    public DbSet<Menu> Menus => Set<Menu>();
    public DbSet<MenuClaim> MenuClaims => Set<MenuClaim>();
    public DbSet<AuditTrail> AuditTrails => Set<AuditTrail>();
    public DbSet<AuditOutcome> AuditOutcomes => Set<AuditOutcome>();
    public DbSet<AuditLocation> AuditLocations => Set<AuditLocation>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationUser).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TrackerHelper.Apply(ChangeTracker, _currentUser, _timeProvider.GetUtcNow().UtcDateTime);

        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TrackerHelper.Apply(ChangeTracker, _currentUser, _timeProvider.GetUtcNow().UtcDateTime);

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}