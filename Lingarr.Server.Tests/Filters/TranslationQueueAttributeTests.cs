using System.Threading;
using Hangfire;
using Hangfire.Common;
using Hangfire.MemoryStorage;
using Hangfire.States;
using Hangfire.Storage;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Filters;
using Lingarr.Server.Jobs;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Filters;

public class TranslationQueueAttributeTests
{
    [Fact]
    public void OnStateElection_SendsProofreadsToOwnQueue()
    {
        Assert.Equal(TranslationQueues.Proofread, ElectQueue(isProofread: true, isPriority: false));
        Assert.Equal(TranslationQueues.Standard, ElectQueue(isProofread: false, isPriority: false));
        Assert.Equal(TranslationQueues.Priority, ElectQueue(isProofread: true, isPriority: true));
    }

    private static string ElectQueue(bool isProofread, bool isPriority)
    {
        TranslationRequest request = new()
        {
            Title = "Request",
            SourceLanguage = "en",
            TargetLanguage = "ro",
            MediaType = MediaType.Movie,
            Status = TranslationStatus.Pending,
            IsPriority = isPriority
        };
        Job job = isProofread
            ? Job.FromExpression<ProofreadJob>(candidate => candidate.Execute(request, CancellationToken.None))
            : Job.FromExpression<TranslationJob>(candidate => candidate.Execute(request, CancellationToken.None));
        MemoryStorage storage = new();
        EnqueuedState state = new();
        ApplyStateContext applyContext = new(
            storage,
            storage.GetConnection(),
            new Mock<IWriteOnlyTransaction>().Object,
            new BackgroundJob("1", job, System.DateTime.UtcNow),
            state,
            null);
        ElectStateContext context = new(applyContext);
        new TranslationQueueAttribute().OnStateElection(context);
        return ((EnqueuedState)context.CandidateState).Queue;
    }
}
