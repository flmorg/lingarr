using Hangfire.Common;
using Hangfire.States;
using Lingarr.Core.Entities;
using Lingarr.Server.Jobs;

namespace Lingarr.Server.Filters;

public class TranslationQueueAttribute : JobFilterAttribute, IElectStateFilter
{
    public void OnStateElection(ElectStateContext context)
    {
        if (context.CandidateState is not EnqueuedState enqueuedState)
        {
            return;
        }

        TranslationRequest? request = context.BackgroundJob.Job.Args
            .OfType<TranslationRequest>()
            .FirstOrDefault();
        if (request?.IsPriority == true)
        {
            enqueuedState.Queue = TranslationQueues.Priority;
            return;
        }

        enqueuedState.Queue = context.BackgroundJob.Job.Type == typeof(ProofreadJob)
            ? TranslationQueues.Proofread
            : TranslationQueues.Standard;
    }
}
