using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Account documents. Downloads return the upstream 301 redirect to a presigned URL.</summary>
public sealed class DocumentsController(IAlpacaBrokerClient client, ILogger<DocumentsController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/accounts/{account_id}/documents")] public Task<IActionResult> ListDocuments() => Forward();
    [HttpPost("v1/accounts/{account_id}/documents/upload")] public Task<IActionResult> UploadDocument() => Forward();
    [HttpGet("v1/accounts/{account_id}/documents/{document_id}/download")] public Task<IActionResult> DownloadDocument() => Forward();
    [HttpGet("v1/accounts/{account_id}/documents/w8ben/{document_id}/download")] public Task<IActionResult> DownloadW8Ben() => Forward();
}
