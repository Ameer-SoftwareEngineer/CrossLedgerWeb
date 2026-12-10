namespace CrossLedgerWeb.Application.Exceptions;

/// <summary>Thrown identically whether the email simply doesn't match any account, the
/// account isn't an approved Customer, or it has no wallet in the requested currency -
/// collapsing every "no such recipient" reason into one 404 so none of them can be told
/// apart from the outside (no account-enumeration oracle).</summary>
public sealed class RecipientNotFoundException : Exception
{
    public RecipientNotFoundException()
        : base("No recipient was found for that email and currency.")
    {
    }
}
