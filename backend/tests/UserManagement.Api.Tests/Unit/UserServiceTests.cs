using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UserManagement.Api.Common;
using UserManagement.Api.Contracts;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;
using UserManagement.Api.Services;

namespace UserManagement.Api.Tests.Unit;

public sealed class UserServiceTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private PasswordHasher<User> _passwordHasher = null!;
    private UserService _userService = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        await _db.Database.MigrateAsync();

        _passwordHasher = new PasswordHasher<User>();
        _userService = new UserService(
            _db,
            _passwordHasher,
            Options.Create(new ApiMessageOptions()),
            NullLogger<UserService>.Instance);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task CreateAsync_AnonymousUser_CreatesNormalizedUserWithHashedPassword_AndReturnsAccepted()
    {
        var request = new CreateUserRequest("  Jane.Doe@Example.COM ", "Strong!Password2026#", " Jane ", " Doe ");
        var result = await _userService.CreateAsync(request, CallerContext.Anonymous);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.True(result.Value.IsAnonymousAccepted);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.AcceptedMessage));

        var saved = await _db.Users.SingleAsync(u => u.Email == "jane.doe@example.com");
        Assert.Equal("Jane", saved.FirstName);
        Assert.Equal("Doe", saved.LastName);
        Assert.Equal(UserRole.User, saved.Role);
        Assert.True(saved.IsActive);
        Assert.NotEqual(request.Password, saved.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            _passwordHasher.VerifyHashedPassword(saved, saved.PasswordHash, request.Password));
    }

    [Fact]
    public async Task CreateAsync_AnonymousDuplicateEmail_ReturnsIdenticalAccepted_WithoutCreatingDuplicate()
    {
        var first = await _userService.CreateAsync(
            new CreateUserRequest("dup@example.com", "Strong!Password2026#", "First", "User"),
            CallerContext.Anonymous);

        var second = await _userService.CreateAsync(
            new CreateUserRequest("DUP@example.com", "Another!Password2026#", "Second", "User"),
            CallerContext.Anonymous);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.True(second.Value!.IsAnonymousAccepted);
        Assert.Equal(first.Value!.AcceptedMessage, second.Value.AcceptedMessage);
        Assert.Equal(1, await _db.Users.CountAsync(u => u.Email == "dup@example.com"));
    }

    [Fact]
    public async Task CreateAsync_AdminDuplicateEmail_ReturnsConflict()
    {
        var adminCaller = new CallerContext(Guid.NewGuid(), UserRole.Admin);
        var first = await _userService.CreateAsync(
            new CreateUserRequest("admin-created@example.com", "Strong!Password2026#", "Jane", "Doe", UserRole.Admin),
            adminCaller);
        var duplicate = await _userService.CreateAsync(
            new CreateUserRequest("ADMIN-CREATED@example.com", "Strong!Password2026#", "Jane", "Two", UserRole.User),
            adminCaller);

        Assert.True(first.IsSuccess);
        Assert.False(first.Value!.IsAnonymousAccepted);
        Assert.Equal(UserRole.Admin, first.Value.CreatedUser!.Role);
        Assert.Equal(ServiceErrorKind.Conflict, duplicate.ErrorKind);
    }

    [Fact]
    public async Task CreateAsync_BlocksPrivilegeEscalation_ForAnonymousAdminAndAuthenticatedRegularUser()
    {
        var anonAdmin = await _userService.CreateAsync(
            new CreateUserRequest("hacker@example.com", "Strong!Password2026#", "Hack", "Er", UserRole.Admin),
            CallerContext.Anonymous);

        var regularCaller = new CallerContext(Guid.NewGuid(), UserRole.User);
        var userCreatingAccount = await _userService.CreateAsync(
            new CreateUserRequest("friend@example.com", "Strong!Password2026#", "Friend", "User", UserRole.User),
            regularCaller);

        Assert.Equal(ServiceErrorKind.Forbidden, anonAdmin.ErrorKind);
        Assert.Equal(ServiceErrorKind.Forbidden, userCreatingAccount.ErrorKind);
        Assert.Equal(0, await _db.Users.CountAsync());
    }

    [Fact]
    public async Task GetByIdAsync_EnforcesSelfOrAdminRbac_BeforeDatabaseLookup()
    {
        var userA = SeedUser("a@example.com", UserRole.User, DateTimeOffset.UtcNow);
        var userB = SeedUser("b@example.com", UserRole.User, DateTimeOffset.UtcNow);
        _db.Users.AddRange(userA, userB);
        await _db.SaveChangesAsync();

        var callerA = new CallerContext(userA.Id, UserRole.User);
        var adminCaller = new CallerContext(Guid.NewGuid(), UserRole.Admin);

        var selfResult = await _userService.GetByIdAsync(userA.Id, callerA);
        var otherResult = await _userService.GetByIdAsync(userB.Id, callerA);
        var missingAsUser = await _userService.GetByIdAsync(Guid.NewGuid(), callerA);
        var adminExisting = await _userService.GetByIdAsync(userB.Id, adminCaller);
        var adminMissing = await _userService.GetByIdAsync(Guid.NewGuid(), adminCaller);

        Assert.True(selfResult.IsSuccess);
        Assert.Equal(userA.Email, selfResult.Value!.Email);
        Assert.Equal(ServiceErrorKind.Forbidden, otherResult.ErrorKind);
        Assert.Equal(ServiceErrorKind.Forbidden, missingAsUser.ErrorKind);
        Assert.True(adminExisting.IsSuccess);
        Assert.Equal(userB.Email, adminExisting.Value!.Email);
        Assert.Equal(ServiceErrorKind.NotFound, adminMissing.ErrorKind);
    }

    [Fact]
    public async Task ListAsync_ForbidsRegularUser_AndReturnsPaginatedFilteredSortedResultsForAdmin()
    {
        var baseTime = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var u1 = SeedUser("alpha@example.com", UserRole.User, baseTime.AddMinutes(1), firstName: "Alpha", lastName: "One", isActive: true);
        var u2 = SeedUser("beta@example.com", UserRole.Admin, baseTime.AddMinutes(2), firstName: "Beta", lastName: "Two", isActive: true);
        var u3 = SeedUser("gamma@example.com", UserRole.User, baseTime.AddMinutes(3), firstName: "Gamma", lastName: "AlphaSon", isActive: false);
        _db.Users.AddRange(u1, u2, u3);
        await _db.SaveChangesAsync();

        var userCaller = new CallerContext(u1.Id, UserRole.User);
        var adminCaller = new CallerContext(u2.Id, UserRole.Admin);

        var forbidden = await _userService.ListAsync(new UserQueryParameters(), userCaller);
        Assert.Equal(ServiceErrorKind.Forbidden, forbidden.ErrorKind);

        var page1 = await _userService.ListAsync(new UserQueryParameters { Page = 1, PageSize = 2 }, adminCaller);
        Assert.True(page1.IsSuccess);
        Assert.Equal(3, page1.Value!.TotalCount);
        Assert.Equal(2, page1.Value.TotalPages);
        Assert.Equal(2, page1.Value.Items.Count);
        Assert.Equal(u3.Id, page1.Value.Items[0].Id); // CreatedAtUtc DESC
        Assert.Equal(u2.Id, page1.Value.Items[1].Id);

        var page2 = await _userService.ListAsync(new UserQueryParameters { Page = 2, PageSize = 2 }, adminCaller);
        Assert.True(page2.IsSuccess);
        Assert.Equal(3, page2.Value!.TotalCount);
        Assert.Equal(2, page2.Value.TotalPages);
        Assert.Single(page2.Value.Items);
        Assert.Equal(u1.Id, page2.Value.Items[0].Id);

        var searchFiltered = await _userService.ListAsync(
            new UserQueryParameters { Search = "ALPHA", Role = UserRole.User, IsActive = true },
            adminCaller);
        Assert.True(searchFiltered.IsSuccess);
        Assert.Single(searchFiltered.Value!.Items);
        Assert.Equal(u1.Id, searchFiltered.Value.Items[0].Id);

        // SQL LIKE wildcards '%' and '_' must match literally, not return all rows.
        var percentSearch = await _userService.ListAsync(new UserQueryParameters { Search = "%" }, adminCaller);
        var underscoreSearch = await _userService.ListAsync(new UserQueryParameters { Search = "_" }, adminCaller);
        Assert.True(percentSearch.IsSuccess);
        Assert.Empty(percentSearch.Value!.Items);
        Assert.True(underscoreSearch.IsSuccess);
        Assert.Empty(underscoreSearch.Value!.Items);
    }

    [Fact]
    public async Task ListAsync_LargePageBeyondTotalCount_DoesNotOverflowAndReturnsEmptyItems()
    {
        var baseTime = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var u1 = SeedUser("one@example.com", UserRole.User, baseTime.AddMinutes(1));
        var u2 = SeedUser("two@example.com", UserRole.Admin, baseTime.AddMinutes(2));
        _db.Users.AddRange(u1, u2);
        await _db.SaveChangesAsync();

        var adminCaller = new CallerContext(u2.Id, UserRole.Admin);
        var result = await _userService.ListAsync(
            new UserQueryParameters { Page = int.MaxValue, PageSize = UserQueryParameters.MaxPageSize },
            adminCaller);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Empty(result.Value.Items);
        Assert.Equal(2, result.Value.TotalCount);
        Assert.Equal(1, result.Value.TotalPages);
    }

    [Fact]
    public async Task DeactivateAsync_AllowsRegularUserSelfDelete_BlocksOtherIds_AndBlocksAdminSelfDelete()
    {
        var regular = SeedUser("regular@example.com", UserRole.User, DateTimeOffset.UtcNow);
        var other = SeedUser("other@example.com", UserRole.User, DateTimeOffset.UtcNow);
        var admin = SeedUser("admin@example.com", UserRole.Admin, DateTimeOffset.UtcNow);
        _db.Users.AddRange(regular, other, admin);
        await _db.SaveChangesAsync();

        var regularCaller = new CallerContext(regular.Id, UserRole.User);
        var adminCaller = new CallerContext(admin.Id, UserRole.Admin);

        var userDeleteOther = await _userService.DeactivateAsync(other.Id, regularCaller);
        var userDeleteMissing = await _userService.DeactivateAsync(Guid.NewGuid(), regularCaller);
        var userDeleteSelf = await _userService.DeactivateAsync(regular.Id, regularCaller);
        var adminDeleteSelf = await _userService.DeactivateAsync(admin.Id, adminCaller);
        var adminDeleteOther = await _userService.DeactivateAsync(other.Id, adminCaller);
        var adminDeleteMissing = await _userService.DeactivateAsync(Guid.NewGuid(), adminCaller);

        Assert.Equal(ServiceErrorKind.Forbidden, userDeleteOther.ErrorKind);
        Assert.Equal(ServiceErrorKind.Forbidden, userDeleteMissing.ErrorKind);
        Assert.True(userDeleteSelf.IsSuccess);
        Assert.Equal(ServiceErrorKind.Conflict, adminDeleteSelf.ErrorKind);
        Assert.True(adminDeleteOther.IsSuccess);
        Assert.Equal(ServiceErrorKind.NotFound, adminDeleteMissing.ErrorKind);

        var reloadedRegular = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == regular.Id);
        var reloadedOther = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == other.Id);
        var reloadedAdmin = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == admin.Id);
        Assert.False(reloadedRegular.IsActive);
        Assert.NotNull(reloadedRegular.DeactivatedAtUtc);
        Assert.False(reloadedOther.IsActive);
        Assert.True(reloadedAdmin.IsActive);
    }

    [Fact]
    public async Task DbInitializer_IdempotentlySeedsDemoAdminAndRegularUser()
    {
        await DbInitializer.InitializeAsync(_db, _passwordHasher, seedDemoUsers: true);
        await DbInitializer.InitializeAsync(_db, _passwordHasher, seedDemoUsers: true);

        var users = await _db.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync();
        Assert.Equal(2, users.Count);

        var admin = Assert.Single(users, u => u.Email == DbInitializer.DemoAdminEmail);
        var regular = Assert.Single(users, u => u.Email == DbInitializer.DemoUserEmail);

        Assert.Equal(UserRole.Admin, admin.Role);
        Assert.Equal(UserRole.User, regular.Role);
        Assert.Equal(
            PasswordVerificationResult.Success,
            _passwordHasher.VerifyHashedPassword(admin, admin.PasswordHash, DbInitializer.DemoAdminPassword));
        Assert.Equal(
            PasswordVerificationResult.Success,
            _passwordHasher.VerifyHashedPassword(regular, regular.PasswordHash, DbInitializer.DemoUserPassword));
    }

    [Fact]
    public async Task CreateAsync_UsesConfiguredMessagesFromOptions()
    {
        var customMessages = Options.Create(new ApiMessageOptions
        {
            AnonymousRegistrationAccepted = "Custom accepted notice.",
            EmailAlreadyExists = "Custom duplicate conflict."
        });

        var service = new UserService(_db, _passwordHasher, customMessages, NullLogger<UserService>.Instance);
        var anon = await service.CreateAsync(
            new CreateUserRequest("custom@example.com", "Strong!Password2026#", "Custom", "User"),
            CallerContext.Anonymous);
        var adminDup = await service.CreateAsync(
            new CreateUserRequest("custom@example.com", "Strong!Password2026#", "Custom", "Dup"),
            new CallerContext(Guid.NewGuid(), UserRole.Admin));

        Assert.True(anon.IsSuccess);
        Assert.Equal("Custom accepted notice.", anon.Value!.AcceptedMessage);
        Assert.Equal(ServiceErrorKind.Conflict, adminDup.ErrorKind);
        Assert.Equal("Custom duplicate conflict.", adminDup.ErrorMessage);
    }

    [Fact]
    public async Task UpdateAsync_AllowsSelfAndAdmin_EnforcesPreLookupForbidden_AndTrimsNames()
    {
        var regular = SeedUser("regular@example.com", UserRole.User, DateTimeOffset.UtcNow, "OldFirst", "OldLast");
        var other = SeedUser("other@example.com", UserRole.User, DateTimeOffset.UtcNow);
        var admin = SeedUser("admin@example.com", UserRole.Admin, DateTimeOffset.UtcNow);
        _db.Users.AddRange(regular, other, admin);
        await _db.SaveChangesAsync();

        var regularCaller = new CallerContext(regular.Id, UserRole.User);
        var adminCaller = new CallerContext(admin.Id, UserRole.Admin);

        var forbiddenOther = await _userService.UpdateAsync(other.Id, new UpdateUserRequest("Hack", "Name"), regularCaller);
        var forbiddenMissing = await _userService.UpdateAsync(Guid.NewGuid(), new UpdateUserRequest("Hack", "Name"), regularCaller);
        var selfUpdated = await _userService.UpdateAsync(regular.Id, new UpdateUserRequest("  NewFirst ", " NewLast  "), regularCaller);
        var adminUpdatedOther = await _userService.UpdateAsync(other.Id, new UpdateUserRequest("AdminSet", "Name"), adminCaller);
        var adminMissing = await _userService.UpdateAsync(Guid.NewGuid(), new UpdateUserRequest("No", "Body"), adminCaller);

        Assert.Equal(ServiceErrorKind.Forbidden, forbiddenOther.ErrorKind);
        Assert.Equal(ServiceErrorKind.Forbidden, forbiddenMissing.ErrorKind);
        Assert.True(selfUpdated.IsSuccess);
        Assert.Equal("NewFirst", selfUpdated.Value!.FirstName);
        Assert.Equal("NewLast", selfUpdated.Value.LastName);
        Assert.True(adminUpdatedOther.IsSuccess);
        Assert.Equal("AdminSet", adminUpdatedOther.Value!.FirstName);
        Assert.Equal(ServiceErrorKind.NotFound, adminMissing.ErrorKind);
    }

    [Fact]
    public async Task ChangePasswordAsync_RequiresCurrentPasswordForSelf_AllowsAdminResetForOthers_AndEnforcesRbac()
    {
        var regular = SeedUser("regular@example.com", UserRole.User, DateTimeOffset.UtcNow);
        var other = SeedUser("other@example.com", UserRole.User, DateTimeOffset.UtcNow);
        var admin = SeedUser("admin@example.com", UserRole.Admin, DateTimeOffset.UtcNow);
        _db.Users.AddRange(regular, other, admin);
        await _db.SaveChangesAsync();

        var regularCaller = new CallerContext(regular.Id, UserRole.User);
        var adminCaller = new CallerContext(admin.Id, UserRole.Admin);

        var forbiddenOther = await _userService.ChangePasswordAsync(
            other.Id,
            new ChangePasswordRequest("Seeded!Password2026#", "NewStrong!Pass2026#"),
            regularCaller);
        var forbiddenMissing = await _userService.ChangePasswordAsync(
            Guid.NewGuid(),
            new ChangePasswordRequest("Seeded!Password2026#", "NewStrong!Pass2026#"),
            regularCaller);
        var missingCurrent = await _userService.ChangePasswordAsync(
            regular.Id,
            new ChangePasswordRequest(null, "NewStrong!Pass2026#"),
            regularCaller);
        var wrongCurrent = await _userService.ChangePasswordAsync(
            regular.Id,
            new ChangePasswordRequest("Wrong!Password2026#", "NewStrong!Pass2026#"),
            regularCaller);
        var adminSelfMissingCurrent = await _userService.ChangePasswordAsync(
            admin.Id,
            new ChangePasswordRequest(null, "AdminNew!Pass2026#"),
            adminCaller);
        var selfSuccess = await _userService.ChangePasswordAsync(
            regular.Id,
            new ChangePasswordRequest("Seeded!Password2026#", "UserNew!Password2026#"),
            regularCaller);
        var adminResetOther = await _userService.ChangePasswordAsync(
            other.Id,
            new ChangePasswordRequest(null, "ResetBy!Admin2026#"),
            adminCaller);
        var adminResetMissing = await _userService.ChangePasswordAsync(
            Guid.NewGuid(),
            new ChangePasswordRequest(null, "ResetBy!Admin2026#"),
            adminCaller);

        Assert.Equal(ServiceErrorKind.Forbidden, forbiddenOther.ErrorKind);
        Assert.Equal(ServiceErrorKind.Forbidden, forbiddenMissing.ErrorKind);
        Assert.Equal(ServiceErrorKind.Validation, missingCurrent.ErrorKind);
        Assert.Equal(ServiceErrorKind.Validation, wrongCurrent.ErrorKind);
        Assert.Equal(ServiceErrorKind.Validation, adminSelfMissingCurrent.ErrorKind);
        Assert.True(selfSuccess.IsSuccess);
        Assert.True(adminResetOther.IsSuccess);
        Assert.Equal(ServiceErrorKind.NotFound, adminResetMissing.ErrorKind);

        var reloadedRegular = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == regular.Id);
        var reloadedOther = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == other.Id);
        Assert.Equal(
            PasswordVerificationResult.Success,
            _passwordHasher.VerifyHashedPassword(reloadedRegular, reloadedRegular.PasswordHash, "UserNew!Password2026#"));
        Assert.Equal(
            PasswordVerificationResult.Failed,
            _passwordHasher.VerifyHashedPassword(reloadedRegular, reloadedRegular.PasswordHash, "Seeded!Password2026#"));
        Assert.Equal(
            PasswordVerificationResult.Success,
            _passwordHasher.VerifyHashedPassword(reloadedOther, reloadedOther.PasswordHash, "ResetBy!Admin2026#"));
    }

    [Fact]
    public async Task ChangePasswordAsync_RejectsReusingSamePasswordForSelf()
    {
        var regular = SeedUser("samepass@example.com", UserRole.User, DateTimeOffset.UtcNow);
        _db.Users.Add(regular);
        await _db.SaveChangesAsync();

        var result = await _userService.ChangePasswordAsync(
            regular.Id,
            new ChangePasswordRequest("Seeded!Password2026#", "Seeded!Password2026#"),
            new CallerContext(regular.Id, UserRole.User));

        Assert.Equal(ServiceErrorKind.Validation, result.ErrorKind);
    }

    [Fact]
    public async Task ChangePasswordAsync_BlocksAdminResettingAnotherAdmin_AndRotatesSecurityStamp()
    {
        var adminA = SeedUser("admin-a@example.com", UserRole.Admin, DateTimeOffset.UtcNow);
        var adminB = SeedUser("admin-b@example.com", UserRole.Admin, DateTimeOffset.UtcNow);
        var regular = SeedUser("regular-stamp@example.com", UserRole.User, DateTimeOffset.UtcNow);
        var initialRegularStamp = regular.SecurityStamp;
        var initialAdminBStamp = adminB.SecurityStamp;
        _db.Users.AddRange(adminA, adminB, regular);
        await _db.SaveChangesAsync();

        var callerAdminA = new CallerContext(adminA.Id, UserRole.Admin);

        var resetOtherAdmin = await _userService.ChangePasswordAsync(
            adminB.Id,
            new ChangePasswordRequest(null, "Takeover!Pass2026#"),
            callerAdminA);
        var resetRegular = await _userService.ChangePasswordAsync(
            regular.Id,
            new ChangePasswordRequest(null, "ResetUser!Pass2026#"),
            callerAdminA);

        Assert.Equal(ServiceErrorKind.Forbidden, resetOtherAdmin.ErrorKind);
        Assert.True(resetRegular.IsSuccess);

        var reloadedAdminB = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == adminB.Id);
        var reloadedRegular = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == regular.Id);
        Assert.Equal(initialAdminBStamp, reloadedAdminB.SecurityStamp);
        Assert.NotEqual(initialRegularStamp, reloadedRegular.SecurityStamp);
    }

    [Fact]
    public async Task DeactivateAsync_ProtectsLastActiveAdmin_AllowsDeactivatingExtraAdmin_AndRotatesSecurityStamp()
    {
        var adminA = SeedUser("admin-one@example.com", UserRole.Admin, DateTimeOffset.UtcNow);
        var adminB = SeedUser("admin-two@example.com", UserRole.Admin, DateTimeOffset.UtcNow);
        var initialAdminBStamp = adminB.SecurityStamp;
        _db.Users.AddRange(adminA, adminB);
        await _db.SaveChangesAsync();

        var callerAdminA = new CallerContext(adminA.Id, UserRole.Admin);
        var callerExternalAdmin = new CallerContext(Guid.NewGuid(), UserRole.Admin);

        var deactivateB = await _userService.DeactivateAsync(adminB.Id, callerAdminA);
        Assert.True(deactivateB.IsSuccess);

        var reloadedB = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == adminB.Id);
        Assert.False(reloadedB.IsActive);
        Assert.NotEqual(initialAdminBStamp, reloadedB.SecurityStamp);

        // Now adminA is the sole remaining active admin; even another Admin caller cannot deactivate them.
        var deactivateLastAdmin = await _userService.DeactivateAsync(adminA.Id, callerExternalAdmin);
        Assert.Equal(ServiceErrorKind.Conflict, deactivateLastAdmin.ErrorKind);
    }

    [Fact]
    public async Task ProtectedMethods_UnauthenticatedCaller_ReturnUnauthorized()
    {
        var id = Guid.NewGuid();

        var getResult = await _userService.GetByIdAsync(id, CallerContext.Anonymous);
        var listResult = await _userService.ListAsync(new UserQueryParameters(), CallerContext.Anonymous);
        var updateResult = await _userService.UpdateAsync(id, new UpdateUserRequest("First", "Last"), CallerContext.Anonymous);
        var passwordResult = await _userService.ChangePasswordAsync(
            id,
            new ChangePasswordRequest("Old!Password2026#", "New!Password2026#"),
            CallerContext.Anonymous);
        var deactivateResult = await _userService.DeactivateAsync(id, CallerContext.Anonymous);

        Assert.Equal(ServiceErrorKind.Unauthorized, getResult.ErrorKind);
        Assert.Equal(ServiceErrorKind.Unauthorized, listResult.ErrorKind);
        Assert.Equal(ServiceErrorKind.Unauthorized, updateResult.ErrorKind);
        Assert.Equal(ServiceErrorKind.Unauthorized, passwordResult.ErrorKind);
        Assert.Equal(ServiceErrorKind.Unauthorized, deactivateResult.ErrorKind);
    }

    private User SeedUser(
        string email,
        UserRole role,
        DateTimeOffset createdAtUtc,
        string firstName = "Test",
        string lastName = "User",
        bool isActive = true)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            FirstName = firstName,
            LastName = lastName,
            PasswordHash = string.Empty,
            Role = role,
            IsActive = isActive,
            CreatedAtUtc = createdAtUtc,
            DeactivatedAtUtc = isActive ? null : createdAtUtc
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, "Seeded!Password2026#");
        return user;
    }
}
