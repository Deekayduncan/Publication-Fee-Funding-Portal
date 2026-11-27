namespace Service.Notifications;

public interface IReminderRunner
{
    Task RunAsync(CancellationToken cancellationToken);
}
