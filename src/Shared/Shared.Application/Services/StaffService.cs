using System.Data;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.Data.Interfaces;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Results;
using Shared.Application.Interfaces;

namespace Shared.Application.Services
{
    public class StaffService
    {
        private readonly IServiceFactory _serviceFactory;
        private readonly ILogger<StaffService> _logger;
        private readonly IMapper _mapper;
        private readonly IRepository<ApplicationRole> _roleRepo;

        public StaffService(IServiceFactory serviceFactory)
        {
            _serviceFactory = serviceFactory;
            _logger = serviceFactory.GetService<ILogger<StaffService>>();
            _mapper = serviceFactory.GetService<IMapper>();
            _roleRepo = serviceFactory.GetService<IUnitOfWork>().GetRepository<ApplicationRole>();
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
            catch (Exception exception) when (exception is DbUpdateConcurrencyException || exception.GetBaseException() is SqlException { Number: 1205 }
                || exception is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Any(x => x.GetBaseException() is SqlException { Number: 1205 }))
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