using Dapper;
using Microsoft.AspNetCore.Identity;
using Wauly_CRP.Data;
using Wauly_CRP.Models;

namespace Wauly_CRP.Services;

public class AuthenticationService
{
    private readonly DbConnectionFactory _dbConnectionFactory;
    private readonly PasswordHasher<ApplicationUser> _passwordHasher;

    public AuthenticationService(
        DbConnectionFactory dbConnectionFactory,
        PasswordHasher<ApplicationUser> passwordHasher)
    {
        _dbConnectionFactory = dbConnectionFactory;
        _passwordHasher = passwordHasher;
    }

    public async Task<ApplicationUser?> ValidateUserAsync(
        string email,
        string password)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                u.id AS Id,
                u.full_name AS FullName,
                u.email AS Email,
                u.password_hash AS PasswordHash,
                u.team AS Team,
                u.role_id AS RoleId,
                r.rolename AS RoleName,
                u.is_active AS IsActive,
                u.invitation_status AS InvitationStatus,
                u.created_at AS CreatedAt
            FROM users u
            INNER JOIN roles r ON r.roleid = u.role_id
            WHERE LOWER(u.email) = LOWER(@Email)
            LIMIT 1;
            """;

        var user = await connection.QuerySingleOrDefaultAsync<ApplicationUser>(
            sql,
            new { Email = email.Trim() });

        if (user == null ||
            !user.IsActive ||
            string.IsNullOrWhiteSpace(user.PasswordHash))
        {
            return null;
        }

        var result = _passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            password);

        if (result == PasswordVerificationResult.Failed)
            return null;

        // Update last login date and time after successful authentication
        const string updateSql = """
        UPDATE users
        SET last_login = CURRENT_TIMESTAMP
        WHERE id = @UserId;
        """;

        await connection.ExecuteAsync(updateSql, new
        {
            UserId = user.Id
        });

        return user;
    }
}