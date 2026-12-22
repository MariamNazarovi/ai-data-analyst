using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.Application.Dtos.Datasets;
using AIDataAnalyst.Application.Dtos.Sql;
using AIDataAnalyst.Application.Validators;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Validators;

public class DatasetUploadRequestValidatorTests
{
    private readonly DatasetUploadRequestValidator _validator = new(Options.Create(new FileUploadOptions
    {
        MaxFileSizeBytes = 1_000_000,
        MinFileSizeBytes = 8,
        AllowedExtensions = new[] { ".csv", ".xlsx" }
    }));

    [Theory]
    [InlineData("data.csv")]
    [InlineData("DATA.CSV")]
    [InlineData("book.xlsx")]
    public void Validate_AcceptsSupportedFiles(string fileName)
    {
        _validator.Validate(Request(fileName, 500)).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("data.txt")]
    [InlineData("data.xls")]
    [InlineData("")]
    public void Validate_RefusesUnsupportedFileNames(string fileName)
    {
        var result = _validator.Validate(Request(fileName, 500));

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "FileName");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(2_000_000)]
    public void Validate_RefusesSizesOutsideTheLimits(long size)
    {
        var result = _validator.Validate(Request("data.csv", size));

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "SizeBytes");
    }

    private static DatasetUploadRequest Request(string fileName, long size) => new()
    {
        FileName = fileName,
        SizeBytes = size,
        Content = new MemoryStream()
    };
}

public class ChatRequestValidatorTests
{
    private readonly ChatRequestValidator _validator = new();

    [Fact]
    public void Validate_AcceptsAQuestion()
    {
        _validator.Validate(new ChatRequestDto { Question = "What is the average revenue?" })
            .IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    public void Validate_RefusesEmptyOrTrivialQuestions(string question)
    {
        _validator.Validate(new ChatRequestDto { Question = question }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Validate_RefusesAnOversizedQuestion()
    {
        // Stuffing a prompt with a novel is both a cost and an injection vector; it is refused
        // before it reaches the provider.
        _validator.Validate(new ChatRequestDto { Question = new string('x', 1_001) }).IsValid.ShouldBeFalse();
    }
}

public class SqlRequestValidatorTests
{
    [Fact]
    public void SqlExecuteRequestValidator_EnforcesTheConfiguredLength()
    {
        var validator = new SqlExecuteRequestValidator(Options.Create(new QuerySafetyOptions { MaxSqlLength = 20 }));

        validator.Validate(new SqlExecuteRequestDto { Sql = "SELECT * FROM dataset" }).IsValid.ShouldBeFalse();
        validator.Validate(new SqlExecuteRequestDto { Sql = "SELECT 1" }).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void SqlExecuteRequestValidator_RefusesEmptySql()
    {
        var validator = new SqlExecuteRequestValidator(Options.Create(new QuerySafetyOptions()));

        validator.Validate(new SqlExecuteRequestDto { Sql = "" }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void SqlQuestionRequestValidator_RefusesAnEmptyQuestion()
    {
        new SqlQuestionRequestValidator().Validate(new SqlQuestionRequestDto { Question = "" })
            .IsValid.ShouldBeFalse();
    }
}
