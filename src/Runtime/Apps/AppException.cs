using System;

namespace GlieseOS.Runtime.Apps;

/// <summary>
/// An app's code asked for something that is not there: an element its layout does not have,
/// a property an element of that kind does not have. The mistake is the app's, and stops it.
/// </summary>
internal sealed class AppException : Exception
{
    public AppException(string message) : base(message)
    {
    }
}
