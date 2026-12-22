using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.Application.Dtos.Sql;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Validators;

public sealed class ChatRequestValidator : AbstractValidator<ChatRequestDto>
{
    /// <summary>
    /// Questions are capped well below any model limit. A question is a sentence; anything longer is
    /// either a mistake or an attempt to stuff the prompt, and both are better refused here than
    /// paid for at the provider.
    /// </summary>
    private const int MaxQuestionLength = 1_000;

    public ChatRequestValidator()
    {
        RuleFor(x => x.Question)
            .NotEmpty()
            .WithMessage("Ask a question about the dataset.")
            .MinimumLength(2)
            .WithMessage("That question is too short to interpret.")
            .MaximumLength(MaxQuestionLength)
            .WithMessage($"Questions are limited to {MaxQuestionLength} characters.");
    }
}

public sealed class SqlQuestionRequestValidator : AbstractValidator<SqlQuestionRequestDto>
{
    public SqlQuestionRequestValidator()
    {
        RuleFor(x => x.Question)
            .NotEmpty()
            .WithMessage("Describe what you want the query to return.")
            .MinimumLength(2)
            .WithMessage("That question is too short to interpret.")
            .MaximumLength(1_000)
            .WithMessage("Questions are limited to 1000 characters.");
    }
}

/// <summary>
/// Validates the shape of a submitted statement.
/// </summary>
/// <remarks>
/// Only length and presence are checked here. Whether the SQL is safe is decided by the safety
/// validator, which tokenises it properly — duplicating a keyword check in this layer would create
/// two places to keep in step and give a false impression of where the boundary is.
/// </remarks>
public sealed class SqlExecuteRequestValidator : AbstractValidator<SqlExecuteRequestDto>
{
    public SqlExecuteRequestValidator(IOptions<QuerySafetyOptions> options)
    {
        var maxLength = options.Value.MaxSqlLength;

        RuleFor(x => x.Sql)
            .NotEmpty()
            .WithMessage("Enter a SQL query to run.")
            .MaximumLength(maxLength)
            .WithMessage($"Queries are limited to {maxLength} characters.");
    }
}
