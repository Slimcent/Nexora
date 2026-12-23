using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Binders;
using Microsoft.Extensions.Logging;

namespace Nexora.Models.ModelBinding;

public sealed class SingleQueryValueBinder(ILoggerFactory loggerFactory) : IModelBinder
{
    private readonly SimpleTypeModelBinder _binder = new(typeof(string), loggerFactory);

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ValueProviderResult value = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (value.Length > 1)
        {
            bindingContext.ModelState.SetModelValue(bindingContext.ModelName, value);
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Supply this query parameter only once.");
            bindingContext.Result = ModelBindingResult.Failed();
            return Task.CompletedTask;
        }

        return _binder.BindModelAsync(bindingContext);
    }
}
