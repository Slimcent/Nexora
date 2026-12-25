using Microsoft.AspNetCore.Mvc;
using Nexora.Models.Extensions;

namespace Nexora.Api.Controllers;

public abstract class BaseController : ControllerBase
{
    protected string? CurrentUserId => User.GetUserId();
}