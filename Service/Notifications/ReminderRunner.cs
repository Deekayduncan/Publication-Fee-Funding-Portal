namespace Service.Notifications;

public sealed class ReminderRunner : IReminderRunner
{
    public Task RunAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
