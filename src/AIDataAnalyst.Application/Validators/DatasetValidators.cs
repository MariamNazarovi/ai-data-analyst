using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Dtos.Datasets;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Validators;

/// <summary>
/// Validates an upload request before any work is done on it.
/// </summary>
/// <remarks>
/// This is the first of several checks and the cheapest: it rejects on metadata alone. The upload
/// validator in the infrastructure layer then inspects the actual bytes, because a file named
/// <c>.csv</c> is not necessarily a CSV. Both are needed — this one to fail fast, that one to be
/// correct.
/// </remarks>
public sealed class DatasetUploadRequestValidator : AbstractValidator<DatasetUploadRequest>
{
    public DatasetUploadRequestValidator(IOptions<FileUploadOptions> options)
    {
        var settings = options.Value;
        var extensions = string.Join(", ", settings.AllowedExtensions);
        var maxMegabytes = settings.MaxFileSizeBytes / 1024d / 1024d;

        RuleFor(x => x.FileName)
            .NotEmpty()
            .WithMessage("A file name is required.")
            .MaximumLength(255)
            .WithMessage("The file name is too long.")
            .Must(name => settings.AllowedExtensions.Contains(
                Path.GetExtension(name).ToLowerInvariant(),
                StringComparer.OrdinalIgnoreCase))
            .WithMessage($"Only these file types are supported: {extensions}.");

        RuleFor(x => x.SizeBytes)
            .GreaterThanOrEqualTo(settings.MinFileSizeBytes)
            .WithMessage("The file is empty or too small to contain a header row and data.")
            .LessThanOrEqualTo(settings.MaxFileSizeBytes)
            .WithMessage($"The file exceeds the maximum upload size of {maxMegabytes:0.#} MB.");

        RuleFor(x => x.Content)
            .NotNull()
            .WithMessage("The upload contained no content.");
    }
}

/// <summary>Validates preview paging parameters, which arrive from the query string.</summary>
public sealed class PreviewQueryValidator : AbstractValidator<PreviewQuery>
{
    public PreviewQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThan(0)
            .WithMessage("Page numbers start at 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 200)
            .WithMessage("Page size must be between 1 and 200.");

        RuleFor(x => x.Search)
            .MaximumLength(200)
            .WithMessage("The search term is too long.");

        RuleFor(x => x.SortColumn)
            .MaximumLength(200)
            .WithMessage("The sort column name is too long.");
    }
}
