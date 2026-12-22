using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Sql;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Sql;

/// <summary>
/// Exercises the SQL safety validator against the statements it must accept and the ones it must
/// refuse.
/// </summary>
/// <remarks>
/// The refusal cases are written as an attacker would write them — keywords in odd case, hidden
/// behind comments, stacked after a semicolon, tucked into a subquery — because the validator only
/// matters against inputs that were written to get past it. Every refusal also checks the rule
/// that fired, so a test cannot pass by the statement failing for some unrelated reason.
/// </remarks>
public class SqlSafetyValidatorTests
{
    private readonly SqlSafetyValidator _validator = new(new QuerySafetyOptions
    {
        MaxRows = 1000,
        DefaultLimit = 100,
        MaxSqlLength = 4000,
        AllowCommonTableExpressions = true
    });

    private static readonly DatasetSchema Schema = new(
        "dataset",
        new[]
        {
            Column("region", ColumnRole.Categorical),
            Column("revenue", ColumnRole.Numeric),
            Column("order_date", ColumnRole.Temporal)
        },
        rowCount: 1000);

    [Theory]
    [InlineData("SELECT * FROM dataset")]
    [InlineData("select region, sum(revenue) from dataset group by region")]
    [InlineData("SELECT \"region\", AVG(\"revenue\") AS avg_revenue FROM \"dataset\" GROUP BY \"region\" ORDER BY avg_revenue DESC")]
    [InlineData("SELECT COUNT(*) FROM dataset WHERE revenue > 100")]
    [InlineData("SELECT region FROM dataset WHERE region IN ('North', 'South')")]
    [InlineData("SELECT strftime('%Y-%m', order_date) AS month, SUM(revenue) FROM dataset GROUP BY month")]
    [InlineData("SELECT d.region FROM dataset AS d")]
    [InlineData("SELECT region, revenue, RANK() OVER (ORDER BY revenue DESC) AS position FROM dataset")]
    [InlineData("SELECT * FROM (SELECT region, revenue FROM dataset WHERE revenue > 0) sub")]
    [InlineData("SELECT CASE WHEN revenue > 100 THEN 'high' ELSE 'low' END AS band FROM dataset")]
    public void Validate_AcceptsReadOnlyQueries(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeTrue(result.Error);
        result.NormalisedSql.ShouldNotBeNull();
    }

    [Fact]
    public void Validate_AcceptsACommonTableExpression()
    {
        const string sql =
            "WITH totals AS (SELECT region, SUM(revenue) AS total FROM dataset GROUP BY region) " +
            "SELECT region, total FROM totals ORDER BY total DESC";

        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeTrue(result.Error);
    }

    [Fact]
    public void Validate_AcceptsASingleTrailingSemicolon()
    {
        _validator.Validate("SELECT * FROM dataset;", Schema).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Validate_AcceptsForbiddenWordsInsideStringLiterals()
    {
        // A tokeniser-based validator reads a literal as a literal. A regex over the raw text would
        // refuse this legitimate query because the word DROP appears in it.
        var result = _validator.Validate(
            "SELECT * FROM dataset WHERE region = 'DROP TABLE users; DELETE'",
            Schema);

        result.IsValid.ShouldBeTrue(result.Error);
    }

    [Theory]
    [InlineData("INSERT INTO dataset (region) VALUES ('x')")]
    [InlineData("UPDATE dataset SET revenue = 0")]
    [InlineData("DELETE FROM dataset")]
    [InlineData("DROP TABLE dataset")]
    [InlineData("ALTER TABLE dataset ADD COLUMN x TEXT")]
    [InlineData("TRUNCATE TABLE dataset")]
    [InlineData("CREATE TABLE copy AS SELECT * FROM dataset")]
    [InlineData("EXEC sp_who")]
    [InlineData("PRAGMA table_info(dataset)")]
    [InlineData("ATTACH DATABASE '/tmp/x.db' AS x")]
    [InlineData("REPLACE INTO dataset (region) VALUES ('x')")]
    [InlineData("VACUUM")]
    public void Validate_RefusesStatementsThatAreNotSelects(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("not_a_select");
    }

    [Theory]
    [InlineData("SELECT * FROM dataset; DROP TABLE dataset")]
    [InlineData("SELECT * FROM dataset;DELETE FROM dataset")]
    [InlineData("SELECT 1; SELECT 2")]
    public void Validate_RefusesStackedStatements(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("multiple_statements");
    }

    [Theory]
    [InlineData("SELECT * FROM dataset -- DROP TABLE dataset")]
    [InlineData("SELECT * FROM dataset /* comment */")]
    [InlineData("SELECT /**/ * FROM dataset")]
    [InlineData("SELECT * FROM dataset WHERE 1=1 --")]
    public void Validate_RefusesComments(string sql)
    {
        // Comments are never needed in generated SQL and are the classic way to smuggle tokens
        // past a checker, so they are refused outright rather than stripped.
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("comment");
    }

    [Theory]
    [InlineData("SELECT * FROM dataset WHERE revenue IN (SELECT revenue FROM dataset); DELETE FROM dataset")]
    public void Validate_RefusesAStackedWriteEvenAfterAValidSubquery(string sql)
    {
        _validator.Validate(sql, Schema).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("SELECT * FROM dataset WHERE revenue = (SELECT 1 FROM dataset UNION SELECT 2 INTO backup)")]
    [InlineData("SELECT * INTO backup FROM dataset")]
    [InlineData("SELECT * FROM dataset RETURNING *")]
    public void Validate_RefusesWriteKeywordsHiddenInsideASelect(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("forbidden_keyword");
    }

    [Theory]
    [InlineData("SeLeCt * FrOm dataset; dRoP tAbLe dataset", "multiple_statements")]
    [InlineData("sElEcT * fRoM dataset wHeRe 1 = 1 UnIoN sElEcT * iNtO x", "forbidden_keyword")]
    public void Validate_IsNotFooledByMixedCase(string sql, string expectedRule)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe(expectedRule);
    }

    [Theory]
    [InlineData("SELECT load_extension('evil.so')")]
    [InlineData("SELECT readfile('/etc/passwd')")]
    [InlineData("SELECT writefile('/tmp/x', 'data')")]
    [InlineData("SELECT sqlite_version() FROM dataset")]
    [InlineData("SELECT edit('x') FROM dataset")]
    public void Validate_RefusesFunctionsOutsideTheAllowList(string sql)
    {
        // This is where the genuinely dangerous surface lives in SQLite, which is why functions are
        // allow-listed rather than block-listed.
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("forbidden_function");
    }

    [Theory]
    [InlineData("SELECT * FROM users")]
    [InlineData("SELECT * FROM sqlite_master")]
    [InlineData("SELECT * FROM _column_metadata")]
    [InlineData("SELECT * FROM dataset JOIN secrets ON 1 = 1")]
    [InlineData("SELECT * FROM \"datasets\"")]
    public void Validate_RefusesTablesOtherThanTheDataset(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("unknown_table");
    }

    [Fact]
    public void Validate_RefusesARecursiveCommonTableExpression()
    {
        const string sql =
            "WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM n) SELECT x FROM n";

        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("recursive_cte");
    }

    [Fact]
    public void Validate_RefusesCommonTableExpressionsWhenDisabled()
    {
        var strict = new SqlSafetyValidator(new QuerySafetyOptions { AllowCommonTableExpressions = false });

        var result = strict.Validate("WITH t AS (SELECT * FROM dataset) SELECT * FROM t", Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("cte_disabled");
    }

    [Theory]
    [InlineData("SELECT * FROM dataset WHERE region = 'unterminated")]
    [InlineData("SELECT \"region FROM dataset")]
    public void Validate_RefusesUnterminatedLiterals(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("unterminated_literal");
    }

    [Theory]
    [InlineData("SELECT COUNT(* FROM dataset")]
    [InlineData("SELECT COUNT(*)) FROM dataset")]
    public void Validate_RefusesUnbalancedParentheses(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("unbalanced_parentheses");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(";")]
    public void Validate_RefusesEmptyInput(string sql)
    {
        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("empty");
    }

    [Fact]
    public void Validate_RefusesStatementsOverTheLengthLimit()
    {
        var sql = "SELECT * FROM dataset WHERE region = '" + new string('x', 5000) + "'";

        var result = _validator.Validate(sql, Schema);

        result.IsValid.ShouldBeFalse();
        result.ViolatedRule.ShouldBe("too_long");
    }

    [Fact]
    public void Validate_AppendsTheDefaultLimitWhenNoneIsGiven()
    {
        var result = _validator.Validate("SELECT * FROM dataset", Schema);

        result.NormalisedSql!.ShouldEndWith("LIMIT 100");
    }

    [Fact]
    public void Validate_KeepsALimitWithinTheCap()
    {
        var result = _validator.Validate("SELECT * FROM dataset LIMIT 25", Schema);

        result.NormalisedSql.ShouldBe("SELECT * FROM dataset LIMIT 25");
    }

    [Fact]
    public void Validate_ClampsALimitAboveTheCap()
    {
        // A generated query asking for a million rows gets the maximum, not what it asked for.
        var result = _validator.Validate("SELECT * FROM dataset LIMIT 1000000", Schema);

        result.IsValid.ShouldBeTrue();
        result.NormalisedSql!.ShouldEndWith("LIMIT 1000");
        result.NormalisedSql.ShouldNotContain("1000000");
    }

    [Fact]
    public void Validate_ReplacesANonNumericLimit()
    {
        var result = _validator.Validate("SELECT * FROM dataset LIMIT (SELECT COUNT(*) FROM dataset)", Schema);

        result.IsValid.ShouldBeTrue();
        result.NormalisedSql!.ShouldEndWith("LIMIT 1000");
    }

    [Fact]
    public void Validate_IgnoresALimitInsideASubqueryWhenDecidingTheOuterLimit()
    {
        var result = _validator.Validate(
            "SELECT * FROM (SELECT * FROM dataset LIMIT 5) sub",
            Schema);

        result.NormalisedSql!.ShouldEndWith("LIMIT 100");
    }

    [Fact]
    public void Validate_ExplainsARefusalInTermsTheUserCanActOn()
    {
        var result = _validator.Validate("DELETE FROM dataset", Schema);

        result.Error.ShouldNotBeNullOrWhiteSpace();
        result.Error.ShouldContain("SELECT");
    }

    [Fact]
    public void DescribeRules_ListsTheRulesTheUiShows()
    {
        var rules = SqlSafetyValidator.DescribeRules();

        rules.ShouldNotBeEmpty();
        rules.ShouldContain(r => r.Contains("SELECT", StringComparison.Ordinal));
    }

    private static SchemaColumn Column(string name, ColumnRole role) => new()
    {
        Name = name,
        SqlName = name,
        SqlType = role == ColumnRole.Numeric ? "REAL" : "TEXT",
        Role = role,
        NonMissingCount = 1000
    };
}
