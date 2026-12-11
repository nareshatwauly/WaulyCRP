using Dapper;
using Wauly_CRP.Data;
using Wauly_CRP.Models;



namespace Wauly_CRP.Services
{
    public class NotificationService
    {
        private readonly DbConnectionFactory _dbFactory;

        public NotificationService(DbConnectionFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        // Create notifications for every active user in a team.
        public async Task CreateTeamNotificationAsync(
            string recipientTeam,
            string title,
            string message,
            string notificationType,
            int referenceId, string severity,
            int? excludeUserId = null
            )
        {
            await using var connection =
                await _dbFactory.CreateConnectionAsync();

            const string sql = """
            INSERT INTO public.user_notifications
            (
                user_id,
                title,
                message,
                notification_type,
                reference_id,
                reference_type,
            severity
            )
            SELECT
                u.id,
                @Title,
                @Message,
                @NotificationType,
                @ReferenceId,
                'FieldReport',
            @Severity
            FROM public.users u
            WHERE u.team = @RecipientTeam
              AND u.is_active = TRUE
              AND COALESCE(u.invitation_status, 'Accepted') = 'Accepted'
              AND (@ExcludeUserId IS NULL OR u.id <> @ExcludeUserId);
            """;

            await connection.ExecuteAsync(sql, new
            {
                RecipientTeam = recipientTeam,
                Title = title,
                Message = message,
                NotificationType = notificationType,
                ReferenceId = referenceId,
                ExcludeUserId = excludeUserId
            });
        }

        // Get notifications for the logged-in user.
        public async Task<List<UserNotification>> GetNotificationsAsync(
            int userId)
        {
            await using var connection =
                await _dbFactory.CreateConnectionAsync();

            const string sql = """
            SELECT
                id AS Id,
                user_id AS UserId,
                title AS Title,
                message AS Message,
                notification_type AS NotificationType,
                reference_id AS ReferenceId,
                reference_type AS ReferenceType,
                is_read AS IsRead,
                created_at AS CreatedAt,
            severity AS Severity
            FROM public.user_notifications
            WHERE user_id = @UserId
            ORDER BY created_at DESC, id DESC
            LIMIT 50;
            """;

            var result = await connection.QueryAsync<UserNotification>(
                sql, new { UserId = userId });

            return result.ToList();
        }

        // Get unread count.
        public async Task<int> GetUnreadCountAsync(int userId)
        {
            await using var connection =
                await _dbFactory.CreateConnectionAsync();

            const string sql = """
            SELECT COUNT(*)
            FROM public.user_notifications
            WHERE user_id = @UserId
              AND is_read = FALSE;
            """;

            return await connection.ExecuteScalarAsync<int>(
                sql, new { UserId = userId });
        }

        // Mark one notification as read.
        public async Task MarkAsReadAsync(long notificationId, int userId)
        {
            await using var connection =
                await _dbFactory.CreateConnectionAsync();

            const string sql = """
            UPDATE public.user_notifications
            SET
                is_read = TRUE,
                read_at = CURRENT_TIMESTAMP
            WHERE id = @NotificationId
              AND user_id = @UserId
              AND is_read = FALSE;
            """;

            await connection.ExecuteAsync(sql, new
            {
                NotificationId = notificationId,
                UserId = userId
            });
        }

        // Mark all notifications as read.
        public async Task MarkAllAsReadAsync(int userId)
        {
            await using var connection =
                await _dbFactory.CreateConnectionAsync();

            const string sql = """
            UPDATE public.user_notifications
            SET
                is_read = TRUE,
                read_at = CURRENT_TIMESTAMP
            WHERE user_id = @UserId
              AND is_read = FALSE;
            """;

            await connection.ExecuteAsync(sql, new { UserId = userId });
        }
    }
}
