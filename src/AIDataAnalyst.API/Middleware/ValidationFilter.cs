using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AIDataAnalyst.API.Middleware;

/// <summary>
/// Runs the registered FluentValidation validator for every action argument that has one.
/// </summary>
/// <remarks>
/// <para>
/// Applied globally so a controller cannot forget it. The alternative — calling a validator at the
/// top of each action — works right up until someone adds an endpoint and does not, which is
/// exactly the kind of omission that never fails a test.
/// </para>
/// <para>
/// Failures are thrown as a domain validation exception rather than short-circuited into a
/// response, so validation errors travel the same path as every other failure and come back in the
/// same envelope.
/// </para>
/// </remarks>
public sealed class ValidationFilter : IAsyncActionFilter
{
    private readonly IServiceProvider _services;

    public ValidationFilter(IServiceProvider services)
    {
        _services = services;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // The framework's automatic 400 is switched off so every error uses the same envelope, which
        // makes this check mandatory: without it, a malformed body binds as null and the action
        // runs anyway, failing later with a misleading error.
        ThrowIfModelBindingFailed(context);

        var failures = new List<FluentValidation.Results.ValidationFailure>();

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());

            if (_services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var validationContext = new ValidationContext<object>(argument);
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);

            if (!result.IsValid)
            {
                failures.AddRange(result.Errors);
            }
        }

        if (failures.Count > 0)
        {
            var errors = failures
                .GroupBy(f => f.PropertyName)
                .ToDictionary(
                    g => ToCamelCase(g.Key),
                    g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

            throw new Domain.Exceptions.ValidationException(
                "The request contains invalid values.",
                errors);
        }

        await next();
    }

    /// <summary>
    /// Converts model-binding failures — unparseable JSON, a query value of the wrong type — into
    /// the standard validation error.
    /// </summary>
    /// <remarks>
    /// JSON syntax errors are reported with a fixed message rather than the parser's, which names
    /// byte offsets and internal paths that mean nothing to a user of the API.
    /// </remarks>
    private static void ThrowIfModelBindingFailed(ActionExecutingContext context)
    {
        if (context.ModelState.IsValid)
        {
            return;
        }

        var errors = new Dictionary<string, string[]>();

        foreach (var (key, entry) in context.ModelState)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            var isBodySyntaxError = key.StartsWith('$');

            var field = isBodySyntaxError || string.IsNullOrEmpty(key) ? "body" : ToCamelCase(key);

            var messages = entry.Errors
                .Select(e => isBodySyntaxError || string.IsNullOrWhiteSpace(e.ErrorMessage)
                    ? "The request body is not valid JSON."
                    : e.ErrorMessage)
                .Distinct()
                .ToArray();

            errors[field] = errors.TryGetValue(field, out var existing)
                ? existing.Concat(messages).Distinct().ToArray()
                : messages;
        }

        throw new Domain.Exceptions.ValidationException("The request could not be read.", errors);
    }

    /// <summary>
    /// Matches the JSON casing the API uses, so the frontend can map an error straight to a field.
    /// </summary>
    private static string ToCamelCase(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName) || char.IsLower(propertyName[0]))
        {
            return propertyName;
        }

        return char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
    }
}
