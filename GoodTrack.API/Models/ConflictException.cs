using System;

namespace GoodTrack.API.Models;

/// <summary>
/// İstek, kaydın istemcinin gördüğünden farklı olan güncel hâliyle çakışıyor. 409 döner; mesaj kullanıcıya gösterilir.
/// </summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}
