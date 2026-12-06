using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Model binding never reads the request form of this action (spec 0015, fix round 1, VERIFY F1, review L-3): MVC's form
/// value providers read the whole body before the action runs — before the access check — and turn a body over the limit
/// into a framework validation answer. The action reads the form itself, after the access check, and answers its own codes.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class NoFormBindingAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        context.ValueProviderFactories.RemoveType<FormValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<FormFileValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<JQueryFormValueProviderFactory>();
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
