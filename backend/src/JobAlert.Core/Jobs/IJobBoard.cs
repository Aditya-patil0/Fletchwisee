namespace JobAlert.Core.Jobs;

public interface IJobBoard : IJobSource
{
    string Code { get; }
}
