using Application.Common.Models;
using Application.DTO.UserDtos;
using Application.Helpers;
using Application.Interfaces;
using Domain.Common.Models;
using Domain.Constants;
using Domain.Entities;
using Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Application.Services
{
    public class UserService : IUserService
    {
        private readonly IApplicationDbContext _dbContext;
        private readonly IConfiguration _configuration;
        private readonly ILogger<UserService> _logger;
        private readonly LoginAttemptLimiter _loginLimiter;
        private readonly IEmailSender _emailSender;

        public UserService(
            IApplicationDbContext dbContext,
            IConfiguration configuration,
            ILogger<UserService> logger,
            LoginAttemptLimiter loginLimiter,
            IEmailSender emailSender)
        {
            _dbContext = dbContext;
            _configuration = configuration;
            _logger = logger;
            _loginLimiter = loginLimiter;
            _emailSender = emailSender;
        }

        public async Task<IEnumerable<User>> GetAll()
        {
            return await _dbContext.GetAsync<User>();
        }

        public async Task<PagedList<User>> SearchUsersAsync(string searchTerm, int page, int pageSize)
        {
            searchTerm = searchTerm?.Trim()?.ToLower();
            if (string.IsNullOrEmpty(searchTerm))
            {
                return await _dbContext.GetPagedAsync<User>(page, pageSize);
            }

            return await _dbContext.GetPagedAsync<User>(
                page,
                pageSize,
                d => d.FullName.ToLower().Contains(searchTerm) || d.PhoneNumber1.Contains(searchTerm)
            );
        }

        public async Task<User> Create(createUserDTO createUserDTO)
        {
            var userInDb = (await _dbContext.GetAsync<User>(x => x.Email == createUserDTO.Email))?.FirstOrDefault();
            if (userInDb != null)
            {
                throw new DeliveryCoreException(ErrorCodes.USER_ALREADY_EXISTS_CODE);
            }

            IdentityHelpers.GetPasswordHashAndSalt(createUserDTO.Password, out string passwordHash, out string passwordSalt);

            var role = createUserDTO.Role?.Trim();
            if (role != Roles.Admin && role != Roles.Staff)
            {
                throw new DeliveryCoreException(
                    "يجب أن يكون الدور Admin أو Staff فقط.",
                    ErrorCodes.ROLE_NAME_NOT_FOUND,
                    null);
            }

            var user = new User
            {
                Role = role,
                PasswordHash = passwordHash,
                PasswordSalt = passwordSalt,
                Email = createUserDTO.Email,
                FullName = createUserDTO.FullName,
                Address = createUserDTO.Address,
                PhoneNumber1 = createUserDTO.PhoneNumber1,
                PhoneNumber2 = createUserDTO.PhoneNumber2,
                IsActive = createUserDTO.IsActive,
                Permissions = StaffPermissions.NormalizeForRole(role, createUserDTO.Permissions)
            };

            return await _dbContext.AddAsync(user);
        }

        public async Task<User> GetById(int id)
        {
            return (await _dbContext.GetAsync<User>(x => x.Id == id))?.FirstOrDefault();
        }

        public async Task<bool> Delete(int id, int currentUserId)
        {
            if (id == currentUserId)
            {
                throw new DeliveryCoreException(
                    "لا يمكنك حذف حسابك أثناء استخدامه.",
                    ErrorCodes.USER_CANNOT_REMOVE_CODE,
                    null);
            }

            var db = _dbContext._dbContext;
            var user = await db.Set<User>().FirstOrDefaultAsync(u => u.Id == id)
                ?? throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);
            await EnsureAnotherAdminRemainsAsync(user);

            // A user who left any trace is deactivated, not deleted, so "created by" and
            // "closed by" history stays intact.
            var hasHistory =
                await db.Set<Order>().AnyAsync(o => o.CreatedByUserId == id)
                || await db.Set<ClosedBusinessDay>().AnyAsync(d => d.ClosedByUserId == id)
                || await db.Set<ClosedBusinessYear>().AnyAsync(y => y.ClosedByUserId == id)
                || await db.Set<BusinessDayState>().AnyAsync(s => s.UpdatedByUserId == id)
                || await db.Set<CompanyFund>().AnyAsync(f => f.CreatedByUserId == id || f.UpdatedByUserId == id)
                || await db.Set<CompanyFundChangeLog>().AnyAsync(l => l.ChangedByUserId == id);
            if (hasHistory)
            {
                user.IsActive = false;
                await db.SaveChangesAsync();
                return true;
            }

            return await _dbContext.DeleteAsync<User>(id);
        }

        /// <summary>The system must always keep one active admin who can manage it.</summary>
        private async Task EnsureAnotherAdminRemainsAsync(User user)
        {
            if (!user.IsActive || !string.Equals(user.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
                return;

            var another = await _dbContext._dbContext.Set<User>()
                .AnyAsync(u => u.Id != user.Id && u.IsActive && u.Role == Roles.Admin);
            if (!another)
            {
                throw new DeliveryCoreException(
                    "هذا هو المدير النشط الوحيد. أضف مديراً آخر أولاً.",
                    ErrorCodes.USER_CANNOT_REMOVE_CODE,
                    null);
            }
        }

        public async Task SetPasswordAsync(int userId, AdminSetPasswordDto dto)
        {
            var user = (await _dbContext.GetAsync<User>(x => x.Id == userId))?.FirstOrDefault()
                ?? throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);
            IdentityHelpers.GetPasswordHashAndSalt(dto.NewPassword, out var hash, out var salt);
            user.PasswordHash = hash;
            user.PasswordSalt = salt;
            await _dbContext.UpdateAsync(user);
            _loginLimiter.Reset(user.Email);
        }

        public async Task Update(UpdateUserDTO updateUserDTO)
        {
            var userInDb = (await _dbContext.GetAsync<User>(x => x.Id == updateUserDTO.Id))?.FirstOrDefault();
            if (userInDb != null)
            {
                var losesAdmin = !updateUserDTO.IsActive
                    || (!string.IsNullOrWhiteSpace(updateUserDTO.Role) && updateUserDTO.Role.Trim() != Roles.Admin);
                if (losesAdmin)
                    await EnsureAnotherAdminRemainsAsync(userInDb);

                var newEmail = updateUserDTO.Email?.Trim();
                if (!string.IsNullOrWhiteSpace(newEmail)
                    && await _dbContext._dbContext.Set<User>().AnyAsync(u => u.Id != userInDb.Id && u.Email == newEmail))
                {
                    throw new DeliveryCoreException(ErrorCodes.USER_ALREADY_EXISTS_CODE);
                }

                userInDb.FullName = updateUserDTO.FullName;
                userInDb.Address = updateUserDTO.Address;
                userInDb.PhoneNumber1 = updateUserDTO.PhoneNumber1;
                userInDb.PhoneNumber2 = updateUserDTO.PhoneNumber2;
                userInDb.IsActive = updateUserDTO.IsActive;

                if (!string.IsNullOrWhiteSpace(updateUserDTO.Email))
                    userInDb.Email = updateUserDTO.Email.Trim();

                var role = updateUserDTO.Role?.Trim();
                if (!string.IsNullOrWhiteSpace(role))
                {
                    if (role != Roles.Admin && role != Roles.Staff)
                    {
                        throw new DeliveryCoreException(
                            "يجب أن يكون الدور Admin أو Staff فقط.",
                            ErrorCodes.ROLE_NAME_NOT_FOUND,
                            null);
                    }
                    userInDb.Role = role;
                }

                userInDb.Permissions = StaffPermissions.NormalizeForRole(
                    userInDb.Role,
                    updateUserDTO.Permissions);

                await _dbContext.UpdateAsync(userInDb);
            }
            else
            {
                throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);
            }
        }

        public PermissionCatalogDTO GetPermissionCatalog()
        {
            return new PermissionCatalogDTO
            {
                Permissions = StaffPermissions.BuildCatalogItems()
                    .Select(p => new PermissionCatalogItemDTO
                    {
                        Code = p.Code,
                        LabelAr = p.LabelAr,
                        DescriptionAr = p.DescriptionAr,
                        Group = p.Group,
                        Implies = p.Implies.ToList()
                    })
                    .ToList(),
                Presets = StaffPermissions.Presets
                    .Select(p => new PermissionPresetDTO
                    {
                        Id = p.Id,
                        LabelAr = p.LabelAr,
                        DescriptionAr = p.DescriptionAr,
                        Permissions = p.Permissions.ToList()
                    })
                    .ToList()
            };
        }

        public async Task<UpdateUserPermissionsResultDTO> UpdatePermissionsAsync(int userId, UpdateUserPermissionsDTO dto)
        {
            var userInDb = (await _dbContext.GetAsync<User>(x => x.Id == userId))?.FirstOrDefault()
                ?? throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);

            if (string.Equals(userInDb.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
            {
                userInDb.Permissions = StaffPermissions.NormalizeForRole(Roles.Admin, null);
                await _dbContext.UpdateAsync(userInDb);
                return new UpdateUserPermissionsResultDTO
                {
                    UserId = userInDb.Id,
                    Permissions = StaffPermissions.All.ToList(),
                    RequiresReLogin = true,
                    Message = "المدير لديه كل الصلاحيات تلقائياً. يجب إعادة تسجيل الدخول لتطبيق أي تغييرات."
                };
            }

            userInDb.Permissions = StaffPermissions.NormalizeForRole(Roles.Staff, dto?.Permissions);
            await _dbContext.UpdateAsync(userInDb);

            var saved = StaffPermissions.Parse(userInDb.Permissions);
            return new UpdateUserPermissionsResultDTO
            {
                UserId = userInDb.Id,
                Permissions = saved,
                RequiresReLogin = true
            };
        }

        public async Task ChangePasswordAsync(int userId, ChangePasswordDto dto)
        {
            if (dto.NewPassword != dto.ConfirmPassword)
                throw new DeliveryCoreException(ErrorCodes.USER_PASSWORD_NOT_MATCHED_CODE);

            var user = (await _dbContext.GetAsync<User>(x => x.Id == userId))?.FirstOrDefault()
                ?? throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);

            if (!IdentityHelpers.ValidatePassword(dto.CurrentPassword, user.PasswordHash, user.PasswordSalt))
                throw new DeliveryCoreException(ErrorCodes.USER_CURRENT_PASSWORD_INVALID_CODE);

            IdentityHelpers.GetPasswordHashAndSalt(dto.NewPassword, out var hash, out var salt);
            user.PasswordHash = hash;
            user.PasswordSalt = salt;
            await _dbContext.UpdateAsync(user);
        }

        public async Task ForgotPasswordAsync(ForgotPasswordDto dto)
        {
            // Always succeed from the caller's perspective (no email enumeration).
            var email = dto.Email?.Trim();
            if (string.IsNullOrWhiteSpace(email))
                return;

            var user = (await _dbContext.GetAsync<User>(x => x.Email == email))?.FirstOrDefault();
            if (user is null || !user.IsActive)
                return;

            var rawToken = IdentityHelpers.CreateRawResetToken();
            var tokenHash = IdentityHelpers.HashResetToken(rawToken);
            var hours = _configuration.GetValue("Auth:ResetTokenHours", 2);
            var now = DateTime.UtcNow;

            var db = _dbContext._dbContext;
            var existing = await db.Set<PasswordResetToken>()
                .Where(t => t.UserId == user.Id && t.UsedAt == null)
                .ToListAsync();
            foreach (var t in existing)
                t.UsedAt = now;

            db.Set<PasswordResetToken>().Add(new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = tokenHash,
                CreatedAt = now,
                ExpiresAt = now.AddHours(hours)
            });
            await db.SaveChangesAsync();

            var clientBase = (_configuration["Auth:ClientBaseUrl"] ?? "https://localhost:5001").TrimEnd('/');
            var resetLink = $"{clientBase}/users/reset-password?token={Uri.EscapeDataString(rawToken)}";

            if (!_emailSender.IsConfigured)
            {
                // Never write a usable link to the log unless the owner asks for it.
                if (_configuration.GetValue("Auth:LogResetLinks", false))
                    _logger.LogWarning("Password reset link for {Email} (expires in {Hours}h): {ResetLink}", user.Email, hours, resetLink);
                else
                    _logger.LogWarning("Password reset requested for user {UserId}, but email is not configured (Smtp:Host, Smtp:From). An admin can set the password from the users page.", user.Id);
                return;
            }

            // Sent in the background so the response time does not reveal whether the account exists.
            var sender = _emailSender;
            var logger = _logger;
            var to = user.Email;
            var userId = user.Id;
            _ = Task.Run(async () =>
            {
                try
                {
                    await sender.SendAsync(
                        to,
                        "إعادة تعيين كلمة المرور — GO Delivery",
                        $"<div dir=\"rtl\" style=\"font-family:Tahoma,Arial,sans-serif;font-size:16px\"><p>وصلنا طلب لإعادة تعيين كلمة المرور لحسابك.</p><p><a href=\"{resetLink}\">اضغط هنا لاختيار كلمة مرور جديدة</a></p><p>الرابط صالح لمدة {hours} ساعة. إذا لم تطلب ذلك، تجاهل هذه الرسالة.</p></div>");
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Password reset email failed for user {UserId}", userId);
                }
            });
        }

        public async Task ResetPasswordAsync(ResetPasswordDto dto)
        {
            if (dto.NewPassword != dto.ConfirmPassword)
                throw new DeliveryCoreException(ErrorCodes.USER_PASSWORD_NOT_MATCHED_CODE);

            if (string.IsNullOrWhiteSpace(dto.Token))
                throw new DeliveryCoreException(ErrorCodes.USER_RESET_TOKEN_INVALID_CODE);

            var tokenHash = IdentityHelpers.HashResetToken(dto.Token.Trim());
            var now = DateTime.UtcNow;
            var db = _dbContext._dbContext;

            var reset = await db.Set<PasswordResetToken>()
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash);

            if (reset is null || reset.UsedAt != null || reset.ExpiresAt < now || reset.User is null || !reset.User.IsActive)
                throw new DeliveryCoreException(ErrorCodes.USER_RESET_TOKEN_INVALID_CODE);

            IdentityHelpers.GetPasswordHashAndSalt(dto.NewPassword, out var hash, out var salt);
            reset.User.PasswordHash = hash;
            reset.User.PasswordSalt = salt;
            reset.UsedAt = now;

            var siblings = await db.Set<PasswordResetToken>()
                .Where(t => t.UserId == reset.UserId && t.Id != reset.Id && t.UsedAt == null)
                .ToListAsync();
            foreach (var t in siblings)
                t.UsedAt = now;

            await db.SaveChangesAsync();
        }

        public async Task<JwtTokenModel> Authenticate(UserLoginDto userLoginDto)
        {
            if (_loginLimiter.IsBlocked(userLoginDto.Email))
                throw new DeliveryCoreException(ErrorCodes.USER_LOGIN_LOCKED_CODE);

            User user = string.IsNullOrEmpty(userLoginDto.Email)
                ? null
                : (await _dbContext.GetAsync<User>(x => x.Email == userLoginDto.Email))?.FirstOrDefault();

            if (user is null || !IdentityHelpers.ValidatePassword(userLoginDto.Password, user.PasswordHash, user.PasswordSalt))
            {
                _loginLimiter.RecordFailure(userLoginDto.Email);
                throw new DeliveryCoreException(ErrorCodes.USER_NOT_FOUND_CODE);
            }

            _loginLimiter.Reset(userLoginDto.Email);

            if (!user.IsActive)
            {
                throw new DeliveryCoreException(ErrorCodes.USER_ACCOUNT_INACTIVE_CODE);
            }

            // Upgrade legacy HMAC hashes to PBKDF2 on successful login
            if (!user.PasswordHash.StartsWith("PBKDF2$", StringComparison.Ordinal))
            {
                IdentityHelpers.GetPasswordHashAndSalt(userLoginDto.Password, out var hash, out var salt);
                user.PasswordHash = hash;
                user.PasswordSalt = salt;
                await _dbContext.UpdateAsync(user);
            }

            return GenerateToken(user);
        }

        /// <summary>Admin gets every permission; Staff gets the assigned set (default set when empty).</summary>
        public static List<string> EffectivePermissions(string role, string permissions)
        {
            if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
                return StaffPermissions.All.ToList();

            var perms = StaffPermissions.Parse(permissions);
            if (perms.Count == 0 && string.Equals(role, Roles.Staff, StringComparison.OrdinalIgnoreCase))
                perms = StaffPermissions.DefaultStaff.ToList();
            return perms;
        }

        public JwtTokenModel GenerateToken(User user)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]!));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim("UserId", user.Id.ToString()),
            };

            foreach (var perm in EffectivePermissions(user.Role, user.Permissions))
                claims.Add(new Claim(ClaimTypes.Role, perm));

            var currentDate = DateTime.Now;
            var expiresInSeconds = _configuration.GetValue<int>("Jwt:ExpiresIn");
            var expiresIn = currentDate.AddSeconds(expiresInSeconds);
            var token = new JwtSecurityToken(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: expiresIn,
                signingCredentials: credentials);

            return new JwtTokenModel
            {
                AccessToken = new JwtSecurityTokenHandler().WriteToken(token),
                TokenType = "Bearer",
                ExpiresIn = expiresInSeconds
            };
        }
    }
}
