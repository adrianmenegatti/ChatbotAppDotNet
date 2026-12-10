using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace ChatbotAppDotNet.Api.Controllers;

[ApiController]
[Route("api/models")]
public sealed class ModelsController(IModelCatalog models) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ModelList>> Get(CancellationToken cancellationToken)
    {
        try
        {
            var available = await models.GetModelsAsync(cancellationToken);
            var defaultModel = available.Contains(models.DefaultModel) ? models.DefaultModel : available[0];
            return Ok(new ModelList(defaultModel, available, available.Where(ChatbotAppDotNet.Application.Models.ImageModels.SupportsGeneration).ToArray()));
        }
        catch (ChatProviderTimeoutException)
        {
            return Problem(statusCode: 504, title: "Loading available models timed out.");
        }
        catch (ChatProviderException)
        {
            return Problem(statusCode: 502, title: "Could not load available models from the provider.");
        }
    }
}
