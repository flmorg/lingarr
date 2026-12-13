using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Attributes;
using Lingarr.Server.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Models.TranslationRequests;

namespace Lingarr.Server.Controllers;

[ApiController]
[LingarrAuthorize]
[Route("api/[controller]")]
public class TranslationRequestController : ControllerBase
{
    private readonly ITranslationRequestService _translationRequestService;
    private readonly IProofreadRequestService _proofreadRequestService;
    private readonly ITranslationQueueService _translationQueueService;
    private readonly IRetranslationService _retranslationService;

    public TranslationRequestController(
        ITranslationRequestService translationRequestService,
        IProofreadRequestService proofreadRequestService,
        ITranslationQueueService translationQueueService,
        IRetranslationService retranslationService)
    {
        _translationRequestService = translationRequestService;
        _proofreadRequestService = proofreadRequestService;
        _translationQueueService = translationQueueService;
        _retranslationService = retranslationService;
    }

    /// <summary>
    /// Gets a single translation request with its event timeline
    /// </summary>
    /// <param name="id">The ID of the translation request</param>
    /// <response code="200">Returns the translation request detail</response>
    /// <response code="404">If the translation request was not found</response>
    /// <returns>ActionResult containing the translation request detail</returns>
    [HttpGet("{id}")]
    public async Task<ActionResult<TranslationRequestDetail>> GetTranslationRequest(int id)
    {
        var detail = await _translationRequestService.GetTranslationRequest(id);
        if (detail == null)
        {
            return NotFound();
        }

        return Ok(detail);
    }

    /// <summary>
    /// Gets the event timeline and current state of a translation request without its lines
    /// </summary>
    /// <param name="id">The ID of the translation request</param>
    /// <response code="200">Returns the events and state</response>
    /// <response code="404">If the translation request was not found</response>
    /// <returns>ActionResult containing the events and state</returns>
    [HttpGet("{id}/events")]
    public async Task<ActionResult<TranslationRequestEventsResponse>> GetTranslationRequestEvents(int id)
    {
        TranslationRequestEventsResponse? response = await _translationRequestService.GetTranslationRequestEvents(id);
        if (response == null)
        {
            return NotFound();
        }

        return Ok(response);
    }

    /// <summary>
    /// Gets the collection of currently active (Pending or InProgress) translation
    /// requests. Used by the frontend to seed its state on initial load; subsequent
    /// updates are pushed over SignalR on the <c>ActiveTranslations</c> event.
    /// </summary>
    /// <response code="200">Returns the collection of active translation requests</response>
    /// <returns>ActionResult containing the collection of active translation requests</returns>
    [HttpGet("active")]
    public async Task<ActionResult<List<ActiveTranslation>>> GetActiveTranslations()
    {
        var activeTranslations = await _translationRequestService.GetActiveTranslations();
        return Ok(activeTranslations);
    }

    /// <summary>
    /// Retrieves a paginated list of translation requests with optional filtering and sorting
    /// </summary>
    /// <param name="searchQuery">Optional search term to filter requests</param>
    /// <param name="orderBy">Property name to sort the results by</param>
    /// <param name="ascending">Sort direction; true for ascending, false for descending</param>
    /// <param name="pageSize">Number of items per page</param>
    /// <param name="pageNumber">Page number to retrieve</param>
    /// <response code="200">Returns the paginated list of translation requests</response>
    /// <response code="500">If there was an error checking for updates</response>
    /// <returns>ActionResult containing the paginated list of translation requests</returns>
    [HttpGet("requests")]
    public async Task<ActionResult<PagedResult<TranslationRequestListItem>>> GetTranslationRequests(
        string? searchQuery,
        string? orderBy,
        [FromQuery] List<TranslationStatus>? status,
        bool ascending = false,
        int pageSize = 20,
        int pageNumber = 1)
    {
        var value = await _translationRequestService.GetTranslationRequests(
            searchQuery,
            orderBy,
            ascending,
            pageNumber,
            pageSize,
            status);

        return Ok(value);
    }

    /// <summary>
    /// Summarizes the translation queue: counts, throughput, estimated time left and pause state
    /// </summary>
    /// <response code="200">Returns the queue summary</response>
    [HttpGet("queue")]
    public async Task<ActionResult<TranslationQueueStatus>> GetQueue()
    {
        return Ok(await _translationQueueService.GetStatus());
    }

    /// <summary>
    /// Pauses the translation queue. Running jobs finish, pending requests wait.
    /// </summary>
    /// <response code="200">The queue is paused</response>
    [HttpPost("queue/pause")]
    public async Task<ActionResult> PauseQueue()
    {
        await _translationQueueService.SetPaused(true);
        return Ok();
    }

    /// <summary>
    /// Resumes the translation queue
    /// </summary>
    /// <response code="200">The queue is resumed</response>
    [HttpPost("queue/resume")]
    public async Task<ActionResult> ResumeQueue()
    {
        await _translationQueueService.SetPaused(false);
        return Ok();
    }

    /// <summary>
    /// Moves a Pending translation request to the priority queue
    /// </summary>
    /// <param name="runNextRequest">The pending translation request to move</param>
    /// <response code="200">Returns a message describing the result</response>
    /// <response code="404">If the request was not found or is not Pending</response>
    [HttpPost("run-next")]
    public async Task<ActionResult<string>> RunNextTranslationRequest([FromBody] TranslationRequest runNextRequest)
    {
        var result = await _translationRequestService.RunNextTranslationRequest(runNextRequest);
        if (result != null)
        {
            return Ok(result);
        }

        return NotFound(result);
    }

    /// <summary>
    /// Cancels an existing translation request
    /// </summary>
    /// <param name="cancelRequest">The translation request to cancel</param>
    /// <response code="200">Returns the canceled translation request</response>
    /// <response code="404">If the translation request was not found</response>
    /// <response code="500">If there was an error checking for updates</response>
    /// <returns>ActionResult containing the canceled translation request if found, or NotFound if the request doesn't exist</returns>
    [HttpPost("cancel")]
    public async Task<ActionResult<string>> CancelTranslationRequest([FromBody] TranslationRequest cancelRequest)
    {
        var translationRequest = await _translationRequestService.CancelTranslationRequest(cancelRequest);
        if (translationRequest != null)
        {
            return Ok(translationRequest);
        }

        return NotFound(translationRequest);
    }

    /// <summary>
    /// Removes an existing translation request
    /// </summary>
    /// <param name="cancelRequest">The translation request to remove</param>
    /// <response code="200">Returns the removed translation request</response>
    /// <response code="404">If the translation request was not found</response>
    /// <response code="500">If there was an error checking for updates</response>
    /// <returns>ActionResult containing the removed translation request if found, or NotFound if the request doesn't exist</returns>
    [HttpPost("remove")]
    public async Task<ActionResult<string>> RemoveTranslationRequest([FromBody] TranslationRequest cancelRequest)
    {
        var translationRequest = await _translationRequestService.RemoveTranslationRequest(cancelRequest);
        if (translationRequest != null)
        {
            return Ok(translationRequest);
        }

        return NotFound(translationRequest);
    }

    /// <summary>
    /// Retries an existing translation request
    /// Does not delete the current one, just reques
    /// The request with the same information
    /// </summary>
    /// <param name="retryRequest">The translation request to retry</param>
    /// <response code="200">Returns the new translation request</response>
    /// <response code="404">If the translation request was not found</response>
    /// <response code="500">If there was an error checking for updates</response>
    /// <returns>ActionResult containing the new translation request if found, or NotFound if the request doesn't exist</returns>
    [HttpPost("retry")]
    public async Task<ActionResult<string>> RetryTranslationRequest([FromBody] TranslationRequest retryRequest)
    {
        var newTranslationRequest = await _translationRequestService.RetryTranslationRequest(retryRequest);
        if (newTranslationRequest != null)
        {
            return Ok(newTranslationRequest);
        }

        return NotFound(newTranslationRequest);
    }

    /// <summary>
    /// Resumes a Failed, Cancelled or Interrupted translation request, reusing
    /// any lines already translated by a previous attempt.
    /// </summary>
    /// <param name="resumeRequest">The translation request to resume</param>
    /// <response code="200">Returns a message describing the resumed request</response>
    /// <response code="404">If the translation request was not found or is not in a resumable state</response>
    /// <returns>ActionResult containing the resume result message</returns>
    [HttpPost("resume")]
    public async Task<ActionResult<string>> ResumeTranslationRequest([FromBody] TranslationRequest resumeRequest)
    {
        var result = await _translationRequestService.ResumeTranslationRequest(resumeRequest);
        if (result != null)
        {
            return Ok(result);
        }

        return NotFound(result);
    }

    /// <summary>
    /// Queues a proofread pass over every line of a Completed translation request.
    /// </summary>
    /// <param name="proofreadRequest">The translation request to proofread</param>
    /// <response code="200">Returns a message describing the queued proofread</response>
    /// <response code="400">If no configured translation service can proofread</response>
    /// <response code="404">If the request was not found, is not Completed, or has no translated subtitle</response>
    /// <returns>ActionResult containing the proofread result message</returns>
    [HttpPost("proofread")]
    public async Task<ActionResult<string>> ProofreadTranslationRequest(
        [FromBody] TranslationRequest proofreadRequest)
    {
        var status = await _proofreadRequestService.GetProofreadStatus();
        if (!status.Supported)
        {
            return BadRequest("No configured translation service supports proofreading.");
        }

        var result = await _proofreadRequestService.ProofreadTranslationRequest(proofreadRequest);
        if (result != null)
        {
            return Ok(result);
        }

        return NotFound(result);
    }

    /// <summary>
    /// Applies a proofread suggestion to a single line of a translation request.
    /// </summary>
    /// <param name="applyRequest">The translation request id, subtitle position and revised line</param>
    /// <response code="200">Returns a message describing the applied line</response>
    /// <response code="404">If the request or the position was not found</response>
    /// <response code="409">If a proofread holds the subtitle file</response>
    /// <returns>ActionResult containing the apply result message</returns>
    [HttpPost("proofread/line")]
    public async Task<ActionResult<string>> ApplyProofreadLine(
        [FromBody] ProofreadLineApplyRequest applyRequest)
    {
        if (applyRequest.Origin == null)
        {
            return BadRequest("Origin is required.");
        }

        try
        {
            string? result = await _proofreadRequestService.ApplyProofreadLine(applyRequest);
            if (result != null)
            {
                return Ok(result);
            }

            return NotFound(result);
        }
        catch (SubtitleLockedException exception)
        {
            return Conflict(exception.Message);
        }
    }

    /// <summary>
    /// Translates selected lines of a completed translation request again.
    /// </summary>
    /// <param name="id">The ID of the translation request</param>
    /// <param name="retranslateRequest">The subtitle positions to translate again</param>
    /// <response code="200">Returns a message describing the queued job</response>
    /// <response code="400">If no positions were given</response>
    /// <response code="409">If the request does not allow re-translating</response>
    /// <returns>ActionResult containing the queue result message</returns>
    [HttpPost("{id}/retranslate")]
    public async Task<ActionResult<string>> Retranslate(int id, [FromBody] RetranslateRequest retranslateRequest)
    {
        if (retranslateRequest.Positions.Count == 0)
        {
            return BadRequest("Select at least one line.");
        }

        string? result = await _retranslationService.Queue(id, retranslateRequest.Positions);
        if (result == null)
        {
            return Conflict("Lines can only be translated again for a completed request with a translated subtitle.");
        }

        return Ok(result);
    }
}
