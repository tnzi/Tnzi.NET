using Microsoft.Extensions.DependencyInjection;
using Tnzi.Payment.Dtos;
using Tnzi.Payment.Metadata;
using Tnzi.Payment.Options;
using Tnzi.Payment.Services;
using Tnzi.Results;
using PaymentEntity = Tnzi.Payment.Entities.Payment;

namespace Tnzi.Payment.Tests.Integration;

/// <summary>
/// 价外税集成测试：税额必须真正计入应付额并作为回调金额校验基准。
/// TaxOptions 此前只有配置没有消费者，改了不生效。
/// </summary>
public class ExclusiveTaxIntegrationTests : PaymentIntegrationTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.Configure<TaxOptions>(o =>
        {
            o.Enabled = true;
            o.DefaultTaxRate = 13m;
            o.TaxIncluded = false;
        });
    }

    [Fact]
    public async Task CreatePayment_AddsTaxOnTopOfNetAmount()
    {
        var created = await InScopeAsync<IPaymentService, Result<PaymentOrderResultDto>>(
            svc => svc.CreatePaymentAsync(new CreatePaymentDto
            {
                BusinessOrderNo = "ORDER-TAX",
                BusinessType = BusinessType.Order,
                Amount = 100m,
                Currency = "USD",
                ChannelCode = "Null"
            }));

        created.Succeeded.ShouldBeTrue();
        created.Data!.TaxAmount.ShouldBe(13m);
        created.Data.Amount.ShouldBe(113m);

        using var scope = ServiceProvider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<Tnzi.Domain.Repositories.IRepository<PaymentEntity, Guid>>();
        var payment = await repo.FirstOrDefaultAsync(p => p.TradeNo == created.Data.TradeNo);

        payment!.PayableAmount.ShouldBe(113m);
        payment.TaxAmount.ShouldBe(13m);
        payment.OriginalAmount.ShouldBe(100m);
    }
}

/// <summary>
/// 价内税集成测试：标价即应付额，税额只做拆分列示，不额外加价。
/// </summary>
public class InclusiveTaxIntegrationTests : PaymentIntegrationTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.Configure<TaxOptions>(o =>
        {
            o.Enabled = true;
            o.DefaultTaxRate = 25m;
            o.TaxIncluded = true;
        });
    }

    [Fact]
    public async Task CreatePayment_KeepsListedPriceAndSplitsOutTax()
    {
        var created = await InScopeAsync<IPaymentService, Result<PaymentOrderResultDto>>(
            svc => svc.CreatePaymentAsync(new CreatePaymentDto
            {
                BusinessOrderNo = "ORDER-TAX-INC",
                BusinessType = BusinessType.Order,
                Amount = 125m,
                Currency = "USD",
                ChannelCode = "Null"
            }));

        created.Succeeded.ShouldBeTrue();
        // 125 含 25% 税 → 税基 100，税额 25，应付额仍是标价 125
        created.Data!.Amount.ShouldBe(125m);
        created.Data.TaxAmount.ShouldBe(25m);
    }
}

/// <summary>
/// 零小数币种换算：JPY 的最小单位就是 1 日元，按 ×100 换算会多收 100 倍。
/// </summary>
public class CurrencyMinorUnitTests
{
    // decimal literals, not [InlineData] doubles: the runner's double-to-decimal conversion of
    // attribute arguments differs between environments (12.34 can arrive as 12.33999...).
    public static TheoryData<string, decimal, long> ToMinorCases => new()
    {
        { "USD", 12.34m, 1234L },
        { "EUR", 0.99m, 99L },
        { "JPY", 1200m, 1200L },
        { "KRW", 5000m, 5000L },
        { "KWD", 1.234m, 1234L },
    };

    [Theory]
    [MemberData(nameof(ToMinorCases))]
    public void ToMinorUnits_RespectsCurrencyExponent(string currency, decimal amount, long expected)
    {
        CurrencyInfo.ToMinorUnits(amount, currency).ShouldBe(expected);
    }

    public static TheoryData<string, long, decimal> RoundTripCases => new()
    {
        { "USD", 1234L, 12.34m },
        { "JPY", 1200L, 1200m },
        { "KWD", 1234L, 1.234m },
    };

    [Theory]
    [MemberData(nameof(RoundTripCases))]
    public void FromMinorUnits_RoundTrips(string currency, long minorUnits, decimal expected)
    {
        CurrencyInfo.FromMinorUnits(minorUnits, currency).ShouldBe(expected);
    }

    /// <summary>
    /// 不足一个最小单位的尾差必须进位而不是被截断，否则每笔都少收一点
    /// </summary>
    [Fact]
    public void ToMinorUnits_RoundsAwayFromZeroInsteadOfTruncating()
    {
        CurrencyInfo.ToMinorUnits(10.005m, "USD").ShouldBe(1001L);
        CurrencyInfo.ToMinorUnits(10.004m, "USD").ShouldBe(1000L);
    }
}
