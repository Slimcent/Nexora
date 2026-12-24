using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.Data.Extensions;
using Nexora.Data.Interfaces;
using Nexora.Data.Pagination;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Interfaces;
using System.Data;
using System.Globalization;

namespace Shared.Application.Services
{
    public class StaffService : IStaffService
    {
        private readonly IServiceFactory _serviceFactory;
        private readonly ILogger<StaffService> _logger;
        private readonly IMapper _mapper;
        private readonly IRepository<ApplicationRole> _roleRepo;
        private readonly IRepository<Staff> _staffRepo;
        private readonly IUnitOfWork _unitOfWork;

        public StaffService(IServiceFactory serviceFactory)
        {
            _serviceFactory = serviceFactory;
            _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
            _logger = serviceFactory.GetService<ILogger<StaffService>>();
            _mapper = serviceFactory.GetService<IMapper>();
            _roleRepo = _unitOfWork.GetRepository<ApplicationRole>();
            _staffRepo = _unitOfWork.GetRepository<Staff>();
        }

        public async Task<Result<string>> CreateStaff(CreateStaffRequest request)
        {
            if (request is null)
            {
                return Result<string>.ValidationError("Invalid data sent.");
            }

            if (!Guid.TryParseExact(request.RoleId, "D", out Guid roleId))
            {
                return Result<string>.ValidationError("Invalid user creation request.");
            }

            string requestedRoleId = roleId.ToString();
            ApplicationRole? role = await _roleRepo.GetQueryable(x => x.Id == requestedRoleId).Include(x => x.RoleType).SingleOrDefaultAsync();
            if (role is null)
            {
                return Result<string>.NotFound("The role does not exist.");
            }

            Result<bool> roleValidation = ValidateRole(role);
            if (!roleValidation.IsSuccess)
            {
                return Result<string>.FromFailure(roleValidation);
            }

            Result<string> userResult = await _serviceFactory.GetService<IUserService>().CreateUser(request, (user, currentRole, userType) =>
            {
                Result<bool> currentRoleValidation = ValidateRole(currentRole);
                if (!currentRoleValidation.IsSuccess)
                {
                    return currentRoleValidation;
                }

                if (userType.Code != AppConstants.UserTypes.StaffCode)
                {
                    return Result<bool>.ValidationError("The user type and role are incompatible with this account creation request.");
                }

                user.UserRoles.Add(new ApplicationUserRole { RoleId = currentRole.Id });
                Staff staff = _mapper.Map<Staff>(request);
                staff.User = user;
                user.Staff = staff;
                return Result<bool>.Success(true);
            });

            if (!userResult.IsSuccess)
            {
                _logger.LogWarning("Staff creation failed during user creation.");
                return Result<string>.FromFailure(userResult);
            }

            _logger.LogInformation("Staff creation completed successfully.");
            return Result<string>.Created($"Staff with email {userResult.Value} was created successfully");
        }

        public async Task<Result<string>> UpdateStaff(UpdateStaffRequest request)
        {
            if (!Guid.TryParseExact(request.StaffId, "D", out Guid staffId))
            {
                return Result<string>.ValidationError("Provide a Staff ID in hyphenated GUID format.");
            }

            IUnitOfWork unitOfWork = _serviceFactory.GetService<IUnitOfWork>();
            return await unitOfWork.ExecuteWithStrategyAsync(async () =>
            {
                await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                string id = staffId.ToString();

                Staff? staff = await unitOfWork.GetRepository<Staff>().GetQueryable(x => x.Id == id, tracking: true).Include(x => x.User).ThenInclude(x => x.Address).SingleOrDefaultAsync();
                if (staff is null)
                {
                    return Result<string>.NotFound("The staff member does not exist.");
                }

                if (request.GenderId is long genderId && !await unitOfWork.GetRepository<Gender>().GetQueryable(x => x.Id == genderId && x.Active).AnyAsync())
                {
                    return Result<string>.ValidationError("Provide an active gender.");
                }

                _mapper.Map(request, staff);
                _mapper.Map(request, staff.User);
                if (request.Address is not null)
                {
                    staff.User.Address ??= new Address();
                    _mapper.Map(request.Address, staff.User.Address);
                }

                await unitOfWork.SaveChangesAsync();
                await transaction.CommitAsync();
                _logger.LogInformation("Updated staff member {StaffId}.", staff.Id);
                return Result<string>.Success(staff.Id);
            });
        }

        public async Task<Result<string>> ToggleStaffStatus(ToggleStaffStatusRequest request)
        {
            if (request is null || !Guid.TryParseExact(request.StaffId, "D", out Guid staffId))
            {
                return Result<string>.ValidationError("Provide a Staff ID in hyphenated GUID format.");
            }

            IUnitOfWork unitOfWork = _serviceFactory.GetService<IUnitOfWork>();
            try
            {
                return await unitOfWork.ExecuteWithStrategyAsync(async () =>
                {
                    await using IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionScopeAsync(IsolationLevel.Serializable);
                    string id = staffId.ToString();
                    Staff? staff = await unitOfWork.GetRepository<Staff>().GetSingleByAsync(x => x.Id == id, tracking: true);
                    if (staff is null)
                    {
                        return Result<string>.NotFound("The staff member does not exist.");
                    }

                    staff.Active = !staff.Active;
                    await unitOfWork.SaveChangesAsync();
                    await transaction.CommitAsync();
                    _logger.LogInformation("Toggled staff member {StaffId} to active status {Active}.", staff.Id, staff.Active);
                    return Result<string>.Success(staff.Id);
                });
            }
            catch (Exception exception) when (exception is DbUpdateConcurrencyException || exception.ContainsSqlServerError(1205))
            {
                return Result<string>.Conflict("A concurrent write conflicted with the staff member status toggle.");
            }
        }

        public async Task<Result<StaffDetailsResponse>> GetStaff(GetStaffRequest request)
        {
            if (request is null || !Guid.TryParseExact(request.UserId, "D", out Guid userId))
            {
                return Result<StaffDetailsResponse>.ValidationError("Provide a user ID in hyphenated GUID format.");
            }

            string id = userId.ToString("D");
            StaffDetailsResponse? staff = await _serviceFactory.GetService<IUnitOfWork>().GetRepository<Staff>().GetQueryable(x => x.UserId == id)
                .ProjectTo<StaffDetailsResponse>(_mapper.ConfigurationProvider).SingleOrDefaultAsync();

            return staff is null ? Result<StaffDetailsResponse>.NotFound("The staff member does not exist.") : Result<StaffDetailsResponse>.Success(staff);
        }

        public async Task<Result<string>> CreateStaffs(IEnumerable<CreateStaffRequest> requests)
        {
            List<CreateStaffRequest> staffRequests = requests?.ToList() ?? [];
            if (staffRequests.Count == 0 || staffRequests.Any(x => x is null))
            {
                return Result<string>.ValidationError("Provide at least one valid staff creation request.");
            }

            if (staffRequests.Any(x => !Guid.TryParseExact(x.RoleId, "D", out _)))
            {
                return Result<string>.ValidationError("Invalid user creation request.");
            }

            List<string> roleIds = staffRequests.Select(x => Guid.Parse(x.RoleId).ToString()).Distinct().ToList();

            List<ApplicationRole> roles = await _roleRepo.GetQueryable(x => roleIds.Contains(x.Id))
                .Include(x => x.RoleType).ToListAsync();

            if (roles.Count != roleIds.Count)
            {
                return Result<string>.NotFound("One or more specified roles do not exist.");
            }

            foreach (ApplicationRole role in roles)
            {
                Result<bool> roleValidation = ValidateRole(role);
                if (!roleValidation.IsSuccess)
                {
                    return Result<string>.FromFailure(roleValidation);
                }
            }

            _logger.LogInformation("Starting bulk creation of {StaffCount} staff members.", staffRequests.Count);

            Result<string> userResult = await _serviceFactory.GetService<IUserService>().CreateUsers(staffRequests, (request, user, currentRole, userType) =>
            {
                Result<bool> currentRoleValidation = ValidateRole(currentRole);
                if (!currentRoleValidation.IsSuccess)
                {
                    return currentRoleValidation;
                }

                if (userType.Code != AppConstants.UserTypes.StaffCode)
                {
                    return Result<bool>.ValidationError("The user type and role are incompatible with this account creation request.");
                }

                user.UserRoles.Add(new ApplicationUserRole { RoleId = currentRole.Id });
                Staff staff = _mapper.Map<Staff>(request);
                staff.User = user;
                user.Staff = staff;
                return Result<bool>.Success(true);
            });

            if (!userResult.IsSuccess)
            {
                _logger.LogWarning("Bulk staff creation failed during user creation.");
                return Result<string>.FromFailure(userResult);
            }

            _logger.LogInformation("Bulk creation of {StaffCount} staff members completed successfully.", staffRequests.Count);
            return Result<string>.Created($"{staffRequests.Count} staff members were created successfully.");
        }

        public async Task<Result<PagedResponse<StaffDetailsResponse>>> GetStaffs(GetStaffsRequest request)
        {
            if (request is null)
                return Result<PagedResponse<StaffDetailsResponse>>.ValidationError("Invalid data sent.");

            _logger.LogInformation("Retrieving staff members.");

           IQueryable<Staff> query = _staffRepo.GetQueryable();

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                string searchTerm = request.SearchTerm.Trim();
                query = query.Where(x => x.User.FirstName.Contains(searchTerm)
                    || x.User.LastName.Contains(searchTerm)
                    || (x.User.Email != null && x.User.Email.Contains(searchTerm)));
            }

            if (!string.IsNullOrWhiteSpace(request.RoleId))
            {
                query = query.Where(x => x.User.UserRoles.Any(r => r.RoleId == request.RoleId
                    && r.OrganisationMembershipId == null));
            }

            if (request.GenderId.HasValue)
            {
                query = query.Where(x => x.User.GenderId == request.GenderId.Value);
            }

            if (request.StaffActive.HasValue)
            {
                query = query.Where(x => x.Active == request.StaffActive.Value);
            }

            if (request.UserActive.HasValue)
            {
                query = query.Where(x => x.User.Active == request.UserActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(request.StartDate))
            {
                DateTime startDate = DateTime.ParseExact(request.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                query = query.Where(x => x.CreatedAt >= startDate);
            }

            if (!string.IsNullOrWhiteSpace(request.EndDate))
            {
                DateTime endDate = DateTime.ParseExact(request.EndDate, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                    .Date.AddTicks(TimeSpan.TicksPerDay - 1);

                query = query.Where(x => x.CreatedAt <= endDate);
            }

            PagedList<StaffDetailsResponse> staff = await query.ProjectTo<StaffDetailsResponse>(_mapper.ConfigurationProvider)
                .GetPagedItems(request, x => x.StaffId, x => x.OrderBy(s => s.LastName).ThenBy(s => s.FirstName));

            PagedResponse<StaffDetailsResponse> response = new()
            {
                MetaData = staff.MetaData,
                Items = staff
            };

            _logger.LogInformation("Retrieved {StaffCount} staff members.", staff.Count);

            return Result<PagedResponse<StaffDetailsResponse>>.Success(response);
        }

        public async Task<Result<StaffStatisticsResponse>> GetStaffStatistics()
        {
            _logger.LogInformation("Retrieving staff statistics.");

            DateTime today = DateTime.UtcNow.Date;
            DateTime monthStart = new(today.Year, today.Month, 1);
            DateTime yearStart = new(today.Year, 1, 1);

            DateTime tomorrow = today.AddDays(1);
            DateTime nextMonth = monthStart.AddMonths(1);
            DateTime nextYear = yearStart.AddYears(1);

            StaffStatisticsResponse? statistics = await _staffRepo.GetQueryable()
                .GroupBy(x => 1)
                .Select(x => new StaffStatisticsResponse
                {
                    TotalStaff = x.LongCount(),
                    ActiveStaff = x.LongCount(s => s.Active),
                    InactiveStaff = x.LongCount(s => !s.Active),
                    ActiveStaffAccounts = x.LongCount(s => s.User.Active),
                    InactiveStaffAccounts = x.LongCount(s => !s.User.Active),
                    TotalSuperAdmins = x.LongCount(s => s.User.UserRoles.Any(r => r.OrganisationMembershipId == null
                        && r.Role.Code == AppConstants.Roles.SuperAdminCode)),
                    TotalSupportStaff = x.LongCount(s => s.User.UserRoles.Any(r => r.OrganisationMembershipId == null
                        && r.Role.Code == AppConstants.Roles.SupportCode)),
                    StaffRegisteredToday = x.LongCount(s => s.CreatedAt >= today && s.CreatedAt < tomorrow),
                    StaffRegisteredThisMonth = x.LongCount(s => s.CreatedAt >= monthStart && s.CreatedAt < nextMonth),
                    StaffRegisteredThisYear = x.LongCount(s => s.CreatedAt >= yearStart && s.CreatedAt < nextYear)
                }).SingleOrDefaultAsync();

            statistics ??= new StaffStatisticsResponse();

            _logger.LogInformation("Staff statistics retrieved successfully.");

            return Result<StaffStatisticsResponse>.Success(statistics);
        }

        private static Result<bool> ValidateRole(ApplicationRole role)
        {
            if (!role.Active || role.RoleType is not { Active: true, Code: AppConstants.RoleTypes.PlatformCode })
            {
                return Result<bool>.ValidationError("An active Platform role is required.");
            }

            if (role.Code == AppConstants.Roles.SuperAdminCode)
            {
                return Result<bool>.ValidationError("The user type and role are incompatible with this account creation request.");
            }

            return Result<bool>.Success(true);
        }
    }
}