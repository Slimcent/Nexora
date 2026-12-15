using Microsoft.AspNetCore.Mvc;
using Nexora.Models.Extensions;
using System.Security.Claims;

namespace Nexora.Api.Controllers;

public abstract class BaseController : ControllerBase
{
    protected string? CurrentUserId => User.GetUserId();

    protected string? CurrentOrganisationId
    {
        get
        {
            List<Claim> organisationClaims = User.FindAll("organisation_id").ToList();

            if (organisationClaims.Count != 1)
            {
                return null;
            }

            string organisationId = organisationClaims[0].Value;

            return Guid.TryParse(organisationId, out Guid parsedOrganisationId)
                ? parsedOrganisationId.ToString("D")
                : null;
        }
    }

    protected bool HasSelectedOrganisation => CurrentOrganisationId is not null;

    protected bool IsCurrentOrganisation(string? organisationId)
    {
        if (!Guid.TryParse(CurrentOrganisationId, out Guid currentOrganisationId))
        {
            return false;
        }

        if (!Guid.TryParse(organisationId, out Guid requestedOrganisationId))
        {
            return false;
        }

        return currentOrganisationId == requestedOrganisationId;
    }
}