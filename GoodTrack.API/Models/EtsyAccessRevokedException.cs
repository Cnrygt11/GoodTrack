namespace GoodTrack.API.Models;

/// <summary>Etsy yenileme iznini kalıcı olarak reddetti; mağaza yeniden bağlanmalıdır.</summary>
public sealed class EtsyAccessRevokedException : BusinessRuleException
{
    public EtsyAccessRevokedException() : base(Constants.Messages.Etsy.AccessRevoked) { }
}
