using AutoMapper;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.Application.Services;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Enums;
using Nexora.Models.Pagination;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public class MenuServiceTests
{
    [Theory]
    [InlineData("", "Provide a menu name.")]
    [InlineData("   ", "Provide a menu name.")]
    [InlineData(null, "The menu name cannot exceed 200 characters.")]
    public async Task MenuValidatorRejectsInvalidNames(string? name, string message)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        CreateUpdateMenuRequest request = new() { Name = name ?? new string('a', 201) };
        ValidationResult validation = await scope.ServiceProvider.GetRequiredService<IValidator<CreateUpdateMenuRequest>>().ValidateAsync(request);
        Assert.Equal(message, Assert.Single(validation.Errors).ErrorMessage);
    }

    [Fact]
    public void MenuInfrastructureResolvesAndMapsRequestsAndResponses()
    {
        using SqliteTestDatabase database = new();
        using ServiceProvider provider = CreateProvider(database);
        using IServiceScope scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IMenuService>());
        IMapper mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        Menu menu = mapper.Map<Menu>(new CreateUpdateMenuRequest { Name = " Reports " });
        MenuResponse response = mapper.Map<MenuResponse>(menu);
        Assert.Equal("Reports", response.Name);
        Assert.Equal(menu.Id, response.Id);
        Assert.True(response.Active);
    }

    [Fact]
    public async Task MenuLifecyclePersistsChangesAndPreservesDeletionRestrictions()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IMenuService service = scope.ServiceProvider.GetRequiredService<IMenuService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();

        MenuLogger logger = scope.ServiceProvider.GetRequiredService<MenuLogger>();
        MenuResponse root = (await service.AddMenu(new() { Name = " Reports " })).Value!;
        Assert.Equal("Reports", root.Name);
        Assert.Equal(ResultStatus.Conflict, (await service.AddMenu(new() { Name = "reports" })).Status);
        Assert.Equal(ResultStatus.NotFound, (await service.UpdateMenu(Guid.NewGuid().ToString(), new() { Name = "Other" })).Status);
        Assert.Equal("Operations", (await service.UpdateMenu(root.Id, new() { Name = " Operations " })).Value!.Name);
        Assert.False((await service.ActivationToggle(root.Id)).Value);
        Assert.Equal(ResultStatus.NotFound, (await service.GetMenu(root.Id)).Status);
        Assert.Equal(ResultStatus.ValidationError, (await service.UpdateMenu(root.Id, new() { Name = "Other" })).Status);

        MenuResponse other = (await service.AddMenu(new() { Name = "Operations" })).Value!;
        Assert.Equal(ResultStatus.Conflict, (await service.ActivationToggle(root.Id)).Status);
        Assert.True((await service.DeleteMenu(other.Id)).Value);
        Assert.True((await service.ActivationToggle(root.Id)).Value);
        Assert.Equal("Operations", (await service.GetMenu(root.Id)).Value!.Name);

        Menu child = new() { Name = "Child", ParentMenuId = root.Id };
        context.Menus.Add(child);
        await context.SaveChangesAsync();
        Assert.Equal(ResultStatus.Conflict, (await service.DeleteMenu(root.Id)).Status);
        Assert.True((await service.DeleteMenu(child.Id)).Value);
        Assert.True((await service.DeleteMenu(root.Id)).Value);
        Assert.Equal(ResultStatus.NotFound, (await service.DeleteMenu(root.Id)).Status);
        Assert.Contains(logger.Events, x => x.Level == LogLevel.Information && x.Values.Any(v => v.Key == "MenuId" && Equals(v.Value, root.Id)));
        Assert.Contains(logger.Events, x => x.Level == LogLevel.Warning && x.Values.Any(v => v.Key == "Reason"));
        Assert.Contains(logger.Events, x => x.Level == LogLevel.Debug);
    }

    [Fact]
    public async Task ClaimChangesPreserveUnselectedClaimsAndRoleTypeScope()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IMenuService service = scope.ServiceProvider.GetRequiredService<IMenuService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        List<long> roleTypes = await context.RoleTypes.OrderBy(x => x.Id).Select(x => x.Id).Take(2).ToListAsync();
        MenuResponse menu = (await service.AddMenu(new() { Name = "Operations" })).Value!;
        AddClaimsToMenuRequest first = new() { MenuId = menu.Id, RoleTypeId = roleTypes[0], Claims = [" one ", "two", "three"] };
        AddClaimsToMenuRequest more = new() { MenuId = menu.Id, RoleTypeId = roleTypes[0], Claims = ["four", "five", "six", "seven"] };
        AddClaimsToMenuRequest selected = new() { MenuId = menu.Id, RoleTypeId = roleTypes[0], Claims = ["one"] };
        AddClaimsToMenuRequest other = new() { MenuId = menu.Id, RoleTypeId = roleTypes[1], Claims = ["one"] };

        Assert.True((await service.AddMenuClaim(first)).IsSuccess);
        Assert.True((await service.AddMenuClaim(more)).IsSuccess);
        Assert.True((await service.AddMenuClaim(first)).IsSuccess);
        Assert.True((await service.AddMenuClaim(other)).IsSuccess);
        Assert.Equal(8, (await service.GetMenu(menu.Id)).Value!.ClaimCount);
        Assert.Equal(ResultStatus.Conflict, (await service.DeleteMenu(menu.Id)).Status);

        Assert.True((await service.ActivationToggleMenuClaim(selected)).IsSuccess);
        Assert.False(Assert.Single((await service.GetMenuClaims(new GetMenuClaimsRequest { MenuId = menu.Id, Active = false })).Value!).Active);
        Assert.True((await service.AddMenuClaim(selected)).IsSuccess);
        Assert.True((await service.ActivationToggleMenuClaim(selected)).IsSuccess);
        Assert.True((await service.ActivationToggleMenuClaim(selected)).IsSuccess);
        MenuClaimsResponse menuItem = Assert.Single((await service.GetMenuItems([new ClaimMenuResponse { Claim = "one" }], roleTypes[0])).Value!);
        Assert.Equal(menu.Id, menuItem.MenuId);
        Assert.Equal("Operations", menuItem.Menu);
        Assert.Equal("one", Assert.Single(menuItem.Claims));

        Assert.True((await service.DeleteMenuClaim(selected)).IsSuccess);
        Assert.Equal(ResultStatus.NotFound, (await service.ActivationToggleMenuClaim(selected)).Status);
        Assert.Equal(6, (await service.GetMenuClaims(new GetMenuClaimsRequest { MenuId = menu.Id, RoleTypeId = roleTypes[0] })).Value!.Count);
        Assert.Equal("one", Assert.Single((await service.GetMenuClaims(new GetMenuClaimsRequest { MenuId = menu.Id, RoleTypeId = roleTypes[1] })).Value!).Name);
        Assert.False((await service.ActivationToggle(menu.Id)).Value);
        Assert.Equal(ResultStatus.ValidationError, (await service.AddMenuClaim(first)).Status);
        Assert.Equal(ResultStatus.ValidationError, (await service.DeleteMenuClaim(first)).Status);
        Assert.Equal(ResultStatus.ValidationError, (await service.ActivationToggleMenuClaim(first)).Status);
        first.MenuId = Guid.NewGuid().ToString();
        Assert.Equal(ResultStatus.NotFound, (await service.AddMenuClaim(first)).Status);
        Assert.Equal(ResultStatus.NotFound, (await service.DeleteMenuClaim(first)).Status);
        Assert.Equal(ResultStatus.NotFound, (await service.ActivationToggleMenuClaim(first)).Status);
    }

    [Fact]
    public async Task MenuAndClaimPagesUseStableOrderingAndProjectScopedClaims()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IMenuService service = scope.ServiceProvider.GetRequiredService<IMenuService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        List<long> roleTypes = await context.RoleTypes.OrderBy(x => x.Id).Select(x => x.Id).Take(2).ToListAsync();
        MenuResponse beta = (await service.AddMenu(new() { Name = "Beta" })).Value!;
        MenuResponse alpha = (await service.AddMenu(new() { Name = "Alpha" })).Value!;
        Assert.True((await service.AddMenuClaim(new() { MenuId = alpha.Id, RoleTypeId = roleTypes[0], Claims = ["zeta", "alpha"] })).IsSuccess);
        Assert.True((await service.AddMenuClaim(new() { MenuId = alpha.Id, RoleTypeId = roleTypes[1], Claims = ["other"] })).IsSuccess);
        Assert.False((await service.ActivationToggle(beta.Id)).Value);

        PagedResponse<MenuResponse> menus = (await service.GetAllMenus(new() { PageSize = 1 })).Value!;
        Assert.Equal("Alpha", Assert.Single(menus.Items!).Name);
        Assert.Equal(2, menus.MetaData!.TotalCount);
        Assert.Equal("Beta", Assert.Single((await service.GetAllMenus(new() { Active = false, SearchTerm = " bet " })).Value!.Items!).Name);
        Assert.Empty((await service.GetAllMenus(new() { Active = true, SearchTerm = " bet " })).Value!.Items!);

        MenuResponse scoped = Assert.Single((await service.GetMenusWithClaims(new() { RoleTypeId = roleTypes[0] })).Value!.Items!);
        Assert.Equal(2, scoped.ClaimCount);
        Assert.Equal(new[] { "alpha", "zeta" }, scoped.Claims.Select(x => x.Name));
        Assert.All(scoped.Claims, x => { Assert.True(x.Active); Assert.NotEmpty(x.Id); Assert.Equal(roleTypes[0], x.RoleTypeId); });

        PagedResponse<MenuClaimResponse> claims = (await service.GetMenuClaims(new MenuAndClaimRequest { MenuId = alpha.Id, SearchTerm = " a ", PageSize = 1, PageNumber = 2 })).Value!;
        Assert.Equal("zeta", Assert.Single(claims.Items!).Name);
        Assert.Equal(2, claims.MetaData!.TotalCount);
        Assert.Equal(2, claims.MetaData.CurrentPage);
        Assert.Equal(1, claims.MetaData.PageSize);
    }

    private sealed class MenuLogger : ILogger<MenuService>
    {
        public List<(LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> Values)> Events { get; } = [];
        public IDisposable? BeginScope<T>(T state) where T : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<T>(LogLevel logLevel, EventId eventId, T state, Exception? exception, Func<T, Exception?, string> formatter)
        {
            if (state is IReadOnlyList<KeyValuePair<string, object?>> values)
            {
                Events.Add((logLevel, values));
            }
        }
    }

    private static ServiceProvider CreateProvider(SqliteTestDatabase database)
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();
        return new ServiceCollection().AddSingleton(configuration).AddLogging().AddScoped<MenuLogger>().AddScoped<ILogger<MenuService>>(x => x.GetRequiredService<MenuLogger>()).AddNexoraData().AddSharedServices(configuration)
            .AddScoped<NexoraDbContext>(_ => database.CreateContext()).BuildServiceProvider(validateScopes: true);
    }
}