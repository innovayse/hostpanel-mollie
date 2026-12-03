using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Infrastructure;

/// <summary>The paths and queries the plugin calls: what they carry and that no id can change their shape.</summary>
public sealed class MollieEndpointsTests
{
    /// <summary>The path of a payment holds its id, escaped.</summary>
    [Fact]
    public void Payment_EscapesTheId()
    {
        Assert.Equal("/v2/payments/tr_7UhSN1zuXS", MollieEndpoints.Payment("tr_7UhSN1zuXS"));
        Assert.Equal("/v2/payments/..%2Fcustomers", MollieEndpoints.Payment("../customers"));
    }

    /// <summary>The refund paths hang off the payment, and the list asks for the biggest page.</summary>
    [Fact]
    public void Refunds_HangOffThePayment()
    {
        Assert.Equal("/v2/payments/tr_1/refunds", MollieEndpoints.Refunds("tr_1"));
        Assert.Equal("/v2/payments/tr_1/refunds?limit=250", MollieEndpoints.RefundList("tr_1"));
    }

    /// <summary>The path of one refund hangs off the payment, with both ids escaped.</summary>
    [Fact]
    public void Refund_HangsOffThePaymentWithBothIdsEscaped()
    {
        Assert.Equal("/v2/payments/tr_1/refunds/re_1", MollieEndpoints.Refund("tr_1", "re_1"));
        Assert.Equal("/v2/payments/a%2Fb/refunds/c%2Fd", MollieEndpoints.Refund("a/b", "c/d"));
    }

    /// <summary>The mandate paths hang off the customer, with the ids escaped.</summary>
    [Fact]
    public void Mandates_HangOffTheCustomer()
    {
        Assert.Equal("/v2/customers/cst_1/mandates?limit=250", MollieEndpoints.MandateList("cst_1"));
        Assert.Equal("/v2/customers/cst_1/mandates/mdt_1", MollieEndpoints.Mandate("cst_1", "mdt_1"));
        Assert.Equal("/v2/customers/a%2Fb/mandates/c%2Fd", MollieEndpoints.Mandate("a/b", "c/d"));
    }

    /// <summary>The payments of a customer start from the first page, or from a cursor, escaped.</summary>
    [Fact]
    public void CustomerPayments_StartFromTheFirstPageOrACursor()
    {
        Assert.Equal("/v2/customers/cst_1/payments?limit=250", MollieEndpoints.CustomerPayments("cst_1", null));
        Assert.Equal(
            "/v2/customers/cst_1/payments?limit=250&from=tr_9", MollieEndpoints.CustomerPayments("cst_1", "tr_9"));
        Assert.Equal(
            "/v2/customers/cst_1/payments?limit=250&from=a%26b", MollieEndpoints.CustomerPayments("cst_1", "a&b"));
    }

    /// <summary>The collections the plugin creates in are fixed.</summary>
    [Fact]
    public void Collections_AreFixed()
    {
        Assert.Equal("https://api.mollie.com", MollieEndpoints.BaseAddress);
        Assert.Equal("/v2/payments", MollieEndpoints.Payments);
        Assert.Equal("/v2/customers", MollieEndpoints.Customers);
        Assert.Equal("/v2/methods", MollieEndpoints.Methods);
    }
}
