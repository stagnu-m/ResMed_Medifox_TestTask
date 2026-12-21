using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using UserManagement.Api.Contracts;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;

namespace UserManagement.Api.Tests.Integration;

public sealed class UsersApiIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task AdminLogin_AndListUsers_Returns200WithPaginationMetadata_AndNoEmailInJwt()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var auth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "email");
        Assert.Equal(auth.User.Id.ToString(), jwt.Claims.Single(c => c.Type == "sub").Value);
        Assert.Equal("Admin", jwt.Claims.Single(c => c.Type == "role").Value);

        SetBearer(client, auth.AccessToken);
        var response = await client.GetAsync("/api/users?page=1&pageSize=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<UserResponse>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.PageSize);
        Assert.True(page.TotalCount >= 2);
        Assert.True(page.TotalPages >= 2);
        Assert.Single(page.Items);
    }

    [Fact]
    public async Task AnonymousRegistration_ReturnsIdentical202ForNewAndDuplicateEmail_ThenAllowsLoginAndSelfGet()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var payload = new CreateUserRequest("jane.doe@example.com", "Strong!Password2026#", "Jane", "Doe");
        var firstRes = await client.PostAsJsonAsync("/api/users", payload);
        var secondRes = await client.PostAsJsonAsync("/api/users", payload);

        Assert.Equal(HttpStatusCode.Accepted, firstRes.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, secondRes.StatusCode);

        var firstBody = await firstRes.Content.ReadFromJsonAsync<CreateUserAcceptedResponse>(JsonOptions);
        var secondBody = await secondRes.Content.ReadFromJsonAsync<CreateUserAcceptedResponse>(JsonOptions);
        Assert.NotNull(firstBody);
        Assert.Equal(firstBody.Message, secondBody!.Message);

        var auth = await LoginAsync(client, "jane.doe@example.com", "Strong!Password2026#");
        SetBearer(client, auth.AccessToken);

        var selfRes = await client.GetAsync($"/api/users/{auth.User.Id}");
        Assert.Equal(HttpStatusCode.OK, selfRes.StatusCode);
        var rawJson = await selfRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);

        var profile = JsonSerializer.Deserialize<UserResponse>(rawJson, JsonOptions);
        Assert.NotNull(profile);
        Assert.Equal("jane.doe@example.com", profile.Email);
        Assert.Equal(UserRole.User, profile.Role);
    }

    [Fact]
    public async Task PasswordWithSqlInjectionPayload_RegistersAndLogsInSafely_LeavingUsersTableIntact()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        const string sqlInjectionPassword = "P@ssw0rd123456'; DROP TABLE Users;--";
        var registerRes = await client.PostAsJsonAsync(
            "/api/users",
            new CreateUserRequest("sqli@example.com", sqlInjectionPassword, "Sql", "Safe"));

        Assert.Equal(HttpStatusCode.Accepted, registerRes.StatusCode);

        var auth = await LoginAsync(client, "sqli@example.com", sqlInjectionPassword);
        Assert.Equal("sqli@example.com", auth.User.Email);

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        SetBearer(client, adminAuth.AccessToken);
        var listRes = await client.GetAsync("/api/users?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var page = await listRes.Content.ReadFromJsonAsync<PagedResponse<UserResponse>>(JsonOptions);
        Assert.NotNull(page);
        Assert.True(page.TotalCount >= 3);
    }

    [Fact]
    public async Task RegularUser_ForbiddenFromListingAllUsers_AndFromOtherOrNonExistentUserIds()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);
        SetBearer(client, userAuth.AccessToken);

        var listRes = await client.GetAsync("/api/users");
        var otherRes = await client.GetAsync($"/api/users/{adminAuth.User.Id}");
        var missingRes = await client.GetAsync($"/api/users/{Guid.NewGuid()}");
        var selfRes = await client.GetAsync($"/api/users/{userAuth.User.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, listRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, missingRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, selfRes.StatusCode);
    }

    [Fact]
    public async Task RegularUser_CanSelfDeactivate_CannotDeactivateOthers_AndCannotLoginAfterward()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);
        SetBearer(client, userAuth.AccessToken);

        var deleteAdmin = await client.DeleteAsync($"/api/users/{adminAuth.User.Id}");
        var deleteRandom = await client.DeleteAsync($"/api/users/{Guid.NewGuid()}");
        var deleteSelf = await client.DeleteAsync($"/api/users/{userAuth.User.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, deleteAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deleteRandom.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleteSelf.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var relogin = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, relogin.StatusCode);
    }

    [Fact]
    public async Task Admin_CanCreateAdmin_Gets409OnDuplicateAndSelfDelete_And404OnMissingId()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        SetBearer(client, adminAuth.AccessToken);

        var createPayload = new CreateUserRequest("second.admin@example.com", "Admin!Second2026#", "Second", "Admin", UserRole.Admin);
        var created = await client.PostAsJsonAsync("/api/users", createPayload);
        var duplicate = await client.PostAsJsonAsync("/api/users", createPayload);
        var selfDelete = await client.DeleteAsync($"/api/users/{adminAuth.User.Id}");
        var missing = await client.GetAsync($"/api/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("application/problem+json", duplicate.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Conflict, selfDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task PrivilegeEscalation_AndUnauthenticatedCalls_Return403And401()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var unauthList = await client.GetAsync("/api/users");
        var unauthGet = await client.GetAsync($"/api/users/{Guid.NewGuid()}");
        var unauthDelete = await client.DeleteAsync($"/api/users/{Guid.NewGuid()}");
        var anonAdmin = await client.PostAsJsonAsync(
            "/api/users",
            new CreateUserRequest("evil@example.com", "Strong!Password2026#", "Evil", "Admin", UserRole.Admin));

        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);
        SetBearer(client, userAuth.AccessToken);
        var regularUserCreate = await client.PostAsJsonAsync(
            "/api/users",
            new CreateUserRequest("other@example.com", "Strong!Password2026#", "Other", "User", UserRole.User));

        Assert.Equal(HttpStatusCode.Unauthorized, unauthList.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthGet.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthDelete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, anonAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, regularUserCreate.StatusCode);
    }

    [Fact]
    public async Task InvalidPayloads_AndUnboundedPagination_Return400ValidationProblemDetails()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var shortPass = await client.PostAsJsonAsync(
            "/api/users",
            new CreateUserRequest("short@example.com", "Short1!", "Short", "Pass"));
        var noSpecial = await client.PostAsJsonAsync(
            "/api/users",
            new CreateUserRequest("nospecial@example.com", "NoSpecialChar1234", "No", "Special"));
        var badEmail = await client.PostAsJsonAsync(
            "/api/users",
            new CreateUserRequest("not-an-email", "Strong!Password2026#", "Bad", "Email"));

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        SetBearer(client, adminAuth.AccessToken);
        var badPagination = await client.GetAsync("/api/users?page=0&pageSize=101");
        var overflowPagination = await client.GetAsync($"/api/users?page={int.MaxValue}&pageSize=100");

        Assert.Equal(HttpStatusCode.BadRequest, shortPass.StatusCode);
        Assert.Equal("application/problem+json", shortPass.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, noSpecial.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badPagination.StatusCode);
        Assert.Equal("application/problem+json", badPagination.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, overflowPagination.StatusCode);
        Assert.Equal("application/problem+json", overflowPagination.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task OpenApiDocument_Returns200_WithBearerSecuritySchemeAndEndpoints()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.True(root.TryGetProperty("paths", out var paths));
        Assert.True(paths.TryGetProperty("/api/auth/login", out var loginPath));
        Assert.True(loginPath.GetProperty("post").GetProperty("responses").TryGetProperty("429", out _));
        Assert.True(paths.TryGetProperty("/api/users", out var usersPath));
        Assert.True(usersPath.GetProperty("post").GetProperty("responses").TryGetProperty("429", out _));
        var pageParam = usersPath.GetProperty("get").GetProperty("parameters")
            .EnumerateArray()
            .Single(p => p.GetProperty("name").GetString() == "Page");
        Assert.Equal(UserQueryParameters.MaxPage, pageParam.GetProperty("schema").GetProperty("maximum").GetInt32());
        Assert.True(paths.TryGetProperty("/api/users/{id}", out var userByIdPath));
        Assert.True(userByIdPath.TryGetProperty("put", out _));
        Assert.True(paths.TryGetProperty("/api/users/{id}/password", out var passwordPath));
        Assert.True(passwordPath.TryGetProperty("put", out var passwordPut));
        Assert.True(passwordPut.GetProperty("responses").TryGetProperty("429", out _));

        Assert.True(root.TryGetProperty("components", out var components));
        Assert.True(components.TryGetProperty("securitySchemes", out var schemes));
        Assert.True(schemes.TryGetProperty("Bearer", out _));
        Assert.True(components.TryGetProperty("schemas", out var schemas));
        Assert.True(schemas.TryGetProperty("UserRole", out var userRoleSchema));
        var enumValues = userRoleSchema.GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.Contains("User", enumValues);
        Assert.Contains("Admin", enumValues);
    }

    [Fact]
    public async Task RegularUser_CanUpdateOwnNameAndPassword_CannotUpdateOthers_AndLogsInWithNewPassword()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);
        SetBearer(client, userAuth.AccessToken);

        var forbiddenUpdate = await client.PutAsJsonAsync(
            $"/api/users/{adminAuth.User.Id}",
            new UpdateUserRequest("Hacked", "Admin"));
        var forbiddenPassword = await client.PutAsJsonAsync(
            $"/api/users/{adminAuth.User.Id}/password",
            new ChangePasswordRequest(DbInitializer.DemoUserPassword, "Hacked!Password2026#"));

        Assert.Equal(HttpStatusCode.Forbidden, forbiddenUpdate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPassword.StatusCode);

        var updatedNameRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}",
            new UpdateUserRequest("Updated", "Person"));
        Assert.Equal(HttpStatusCode.OK, updatedNameRes.StatusCode);
        var updatedUser = await updatedNameRes.Content.ReadFromJsonAsync<UserResponse>(JsonOptions);
        Assert.Equal("Updated", updatedUser!.FirstName);
        Assert.Equal("Person", updatedUser.LastName);
        Assert.Equal(UserRole.User, updatedUser.Role);

        var weakPasswordRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}/password",
            new ChangePasswordRequest(DbInitializer.DemoUserPassword, "TooShort1!"));
        var wrongCurrentRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}/password",
            new ChangePasswordRequest("Wrong!Current2026#", "NewValid!Password2026#"));

        Assert.Equal(HttpStatusCode.BadRequest, weakPasswordRes.StatusCode);
        Assert.Equal("application/problem+json", weakPasswordRes.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrentRes.StatusCode);
        Assert.Equal("application/problem+json", wrongCurrentRes.Content.Headers.ContentType?.MediaType);

        const string newPassword = "New!UserPass2026';--";
        var changePasswordRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}/password",
            new ChangePasswordRequest(DbInitializer.DemoUserPassword, newPassword));
        Assert.Equal(HttpStatusCode.NoContent, changePasswordRes.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var oldLoginRes = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, oldLoginRes.StatusCode);

        var newLoginAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, newPassword);
        Assert.Equal("Updated", newLoginAuth.User.FirstName);
        Assert.Equal("Person", newLoginAuth.User.LastName);
    }

    [Fact]
    public async Task Admin_CanResetAnotherUsersPasswordWithoutCurrentPassword()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);

        SetBearer(client, adminAuth.AccessToken);
        const string resetPassword = "AdminReset!Pass2026#";
        var resetRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}/password",
            new ChangePasswordRequest(null, resetPassword));
        Assert.Equal(HttpStatusCode.NoContent, resetRes.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var relogin = await LoginAsync(client, DbInitializer.DemoUserEmail, resetPassword);
        Assert.Equal(userAuth.User.Id, relogin.User.Id);
    }

    [Fact]
    public async Task DeactivatedUser_ExistingJwtIsImmediatelyRejectedWith401()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);

        // Sanity check: token works before deactivation.
        SetBearer(client, userAuth.AccessToken);
        var beforeDeactivate = await client.GetAsync($"/api/users/{userAuth.User.Id}");
        Assert.Equal(HttpStatusCode.OK, beforeDeactivate.StatusCode);

        // Admin deactivates the user while their JWT is still unexpired.
        SetBearer(client, adminAuth.AccessToken);
        var deactivateRes = await client.DeleteAsync($"/api/users/{userAuth.User.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deactivateRes.StatusCode);

        // Previously valid JWT must now be rejected immediately.
        SetBearer(client, userAuth.AccessToken);
        var afterGet = await client.GetAsync($"/api/users/{userAuth.User.Id}");
        var afterPut = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}",
            new UpdateUserRequest("Still", "Trying"));

        Assert.Equal(HttpStatusCode.Unauthorized, afterGet.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterPut.StatusCode);
    }

    [Fact]
    public async Task InvalidEnumNumbers_AndSamePasswordReuse_Return400BadRequest()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        SetBearer(client, adminAuth.AccessToken);

        using var badRoleContent = new StringContent(
            """{"email":"enum99@example.com","password":"Strong!Password2026#","firstName":"Bad","lastName":"Role","role":99}""",
            Encoding.UTF8,
            "application/json");
        var badBodyRoleRes = await client.PostAsync("/api/users", badRoleContent);
        var badQueryRoleRes = await client.GetAsync("/api/users?role=99");

        Assert.Equal(HttpStatusCode.BadRequest, badBodyRoleRes.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badQueryRoleRes.StatusCode);

        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);
        SetBearer(client, userAuth.AccessToken);
        var samePassRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}/password",
            new ChangePasswordRequest(DbInitializer.DemoUserPassword, DbInitializer.DemoUserPassword));

        Assert.Equal(HttpStatusCode.BadRequest, samePassRes.StatusCode);
        Assert.Equal("application/problem+json", samePassRes.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task AuthEndpoints_ExceedingRateLimit_Return429ProblemDetailsWithRetryAfter()
    {
        await using var factory = new ApiWebApplicationFactory();
        await using var limitedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "2",
                    ["RateLimiting:AuthWindowSeconds"] = "60"
                })));
        using var client = limitedFactory.CreateClient();

        var loginPayload = new LoginRequest("nobody@medifox.local", "Wrong!Password2026#");
        var login1 = await client.PostAsJsonAsync("/api/auth/login", loginPayload);
        var login2 = await client.PostAsJsonAsync("/api/auth/login", loginPayload);
        var login3 = await client.PostAsJsonAsync("/api/auth/login", loginPayload);

        Assert.Equal(HttpStatusCode.Unauthorized, login1.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, login2.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, login3.StatusCode);
        Assert.Equal("application/problem+json", login3.Content.Headers.ContentType?.MediaType);
        Assert.True(login3.Headers.Contains("Retry-After"));

        // Registration uses its own per-path bucket so login exhaustion does not block initial signup.
        var signupPayload = new CreateUserRequest("ratelimit@example.com", "Strong!Password2026#", "Rate", "Limit");
        var reg1 = await client.PostAsJsonAsync("/api/users", signupPayload);
        var reg2 = await client.PostAsJsonAsync("/api/users", signupPayload);
        var reg3 = await client.PostAsJsonAsync("/api/users", signupPayload);

        Assert.Equal(HttpStatusCode.Accepted, reg1.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, reg2.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, reg3.StatusCode);
        Assert.Equal("application/problem+json", reg3.Content.Headers.ContentType?.MediaType);
        Assert.True(reg3.Headers.Contains("Retry-After"));

        // Password change also enforces rate limiting on its own bucket.
        await using var pwdFactory = new ApiWebApplicationFactory();
        await using var pwdLimited = pwdFactory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "2",
                    ["RateLimiting:AuthWindowSeconds"] = "60"
                })));
        using var pwdClient = pwdLimited.CreateClient();
        var userAuth = await LoginAsync(pwdClient, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);
        SetBearer(pwdClient, userAuth.AccessToken);

        var wrongChange = new ChangePasswordRequest("Wrong!Current2026#", "BrandNew!Pass2026#");
        var pwd1 = await pwdClient.PutAsJsonAsync($"/api/users/{userAuth.User.Id}/password", wrongChange);
        var pwd2 = await pwdClient.PutAsJsonAsync($"/api/users/{userAuth.User.Id}/password", wrongChange);
        var pwd3 = await pwdClient.PutAsJsonAsync($"/api/users/{userAuth.User.Id}/password", wrongChange);

        Assert.Equal(HttpStatusCode.BadRequest, pwd1.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, pwd2.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, pwd3.StatusCode);
        Assert.Equal("application/problem+json", pwd3.Content.Headers.ContentType?.MediaType);
        Assert.True(pwd3.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task PasswordChangeResetAndSelfDeactivate_ImmediatelyRevokeJwt_AndRejectForgedAdminRole()
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsync(client, DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword);
        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);

        // 1. Self password change immediately revokes the previous JWT via SecurityStamp rotation.
        SetBearer(client, userAuth.AccessToken);
        const string newPass = "UserChanged!Pass2026#";
        var selfChangeRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}/password",
            new ChangePasswordRequest(DbInitializer.DemoUserPassword, newPass));
        Assert.Equal(HttpStatusCode.NoContent, selfChangeRes.StatusCode);

        var afterSelfChange = await client.GetAsync($"/api/users/{userAuth.User.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, afterSelfChange.StatusCode);

        // 2. Re-login with new password succeeds; Admin reset then immediately revokes that token too.
        client.DefaultRequestHeaders.Authorization = null;
        var freshUserAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, newPass);

        SetBearer(client, adminAuth.AccessToken);
        const string adminResetPass = "AdminReset!Pass2026#";
        var adminResetRes = await client.PutAsJsonAsync(
            $"/api/users/{userAuth.User.Id}/password",
            new ChangePasswordRequest(null, adminResetPass));
        Assert.Equal(HttpStatusCode.NoContent, adminResetRes.StatusCode);

        SetBearer(client, freshUserAuth.AccessToken);
        var afterAdminReset = await client.GetAsync($"/api/users/{userAuth.User.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, afterAdminReset.StatusCode);

        // 3. Forged token claiming role=Admin for a regular user's sub+sstamp is rejected by DB role verification.
        client.DefaultRequestHeaders.Authorization = null;
        var postResetAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, adminResetPass);
        var parsedUserJwt = new JwtSecurityTokenHandler().ReadJwtToken(postResetAuth.AccessToken);
        var sstamp = parsedUserJwt.Claims.Single(c => c.Type == "sstamp").Value;
        var forgedAdminJwt = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "UserManagement.Api",
            audience: "UserManagement.Client",
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, postResetAuth.User.Id.ToString()),
                new Claim("role", "Admin"),
                new Claim("sstamp", sstamp),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            ],
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes("integration-test-signing-key-at-least-32-bytes!")),
                SecurityAlgorithms.HmacSha256)));

        SetBearer(client, forgedAdminJwt);
        var forgedListRes = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Unauthorized, forgedListRes.StatusCode);

        // 4. Self-deactivation immediately revokes the user's active JWT as well.
        SetBearer(client, postResetAuth.AccessToken);
        var selfDeactivateRes = await client.DeleteAsync($"/api/users/{postResetAuth.User.Id}");
        Assert.Equal(HttpStatusCode.NoContent, selfDeactivateRes.StatusCode);

        var afterSelfDeactivate = await client.GetAsync($"/api/users/{postResetAuth.User.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, afterSelfDeactivate.StatusCode);
    }

    [Fact]
    public async Task ProductionEnvironment_FailsWithoutSigningKey_HidesSwagger_AndSkipsDemoSeeding()
    {
        await using var missingKeyFactory = new ApiWebApplicationFactory();
        await using var prodMissingKey = missingKeyFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = "",
                    ["SeedDemoUsers"] = "false",
                    ["EnableSwagger"] = "false"
                }));
        });

        Assert.Throws<OptionsValidationException>(() => prodMissingKey.CreateClient());

        await using var validProdFactory = new ApiWebApplicationFactory();
        await using var prodValid = validProdFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = "production-smoke-test-signing-key-at-least-32-bytes!",
                    ["SeedDemoUsers"] = "false",
                    ["EnableSwagger"] = "false"
                }));
        });

        using var client = prodValid.CreateClient();
        var swaggerJson = await client.GetAsync("/swagger/v1/swagger.json");
        var rootRes = await client.GetAsync("/");
        var demoLogin = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(DbInitializer.DemoAdminEmail, DbInitializer.DemoAdminPassword));

        Assert.Equal(HttpStatusCode.NotFound, swaggerJson.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, rootRes.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, demoLogin.StatusCode);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("wrong_signature")]
    [InlineData("wrong_issuer")]
    [InlineData("wrong_audience")]
    [InlineData("alg_none")]
    [InlineData("unknown_sub")]
    public async Task InvalidJwtTokens_Return401Unauthorized(string scenario)
    {
        await using var factory = new ApiWebApplicationFactory();
        using var client = factory.CreateClient();

        var userAuth = await LoginAsync(client, DbInitializer.DemoUserEmail, DbInitializer.DemoUserPassword);
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(userAuth.AccessToken);
        var sstamp = parsed.Claims.Single(c => c.Type == "sstamp").Value;

        const string validKey = "integration-test-signing-key-at-least-32-bytes!";
        const string wrongKey = "completely-different-signing-key-at-least-32-bytes!";

        var sub = scenario == "unknown_sub" ? Guid.NewGuid().ToString() : userAuth.User.Id.ToString();
        var issuer = scenario == "wrong_issuer" ? "Wrong.Issuer" : "UserManagement.Api";
        var audience = scenario == "wrong_audience" ? "Wrong.Audience" : "UserManagement.Client";
        var notBefore = scenario == "expired" ? DateTime.UtcNow.AddHours(-2) : DateTime.UtcNow.AddMinutes(-1);
        var expires = scenario == "expired" ? DateTime.UtcNow.AddMinutes(-5) : DateTime.UtcNow.AddMinutes(30);
        var signingKey = scenario == "wrong_signature" ? wrongKey : validKey;

        string badToken;
        if (scenario == "alg_none")
        {
            var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");
            var payload = Base64UrlEncoder.Encode(JsonSerializer.Serialize(new
            {
                sub,
                role = "User",
                sstamp,
                jti = Guid.NewGuid().ToString(),
                iss = issuer,
                aud = audience,
                nbf = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds(),
                exp = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds()
            }));
            badToken = $"{header}.{payload}.";
        }
        else
        {
            var jwt = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims:
                [
                    new Claim(JwtRegisteredClaimNames.Sub, sub),
                    new Claim("role", "User"),
                    new Claim("sstamp", sstamp),
                    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
                ],
                notBefore: notBefore,
                expires: expires,
                signingCredentials: new SigningCredentials(
                    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    SecurityAlgorithms.HmacSha256));
            badToken = new JwtSecurityTokenHandler().WriteToken(jwt);
        }

        SetBearer(client, badToken);
        var response = await client.GetAsync($"/api/users/{userAuth.User.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<AuthResponse> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        return auth;
    }

    private static void SetBearer(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
}
