namespace Lab_41_RequestBuffer;

public sealed class Koreografi
{
    public static readonly TimeSpan Sure = TimeSpan.FromSeconds(10);

    public TaskCompletionSource IsciBasla { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource IsciYazdi { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource AYazdi { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource BDoktu { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
