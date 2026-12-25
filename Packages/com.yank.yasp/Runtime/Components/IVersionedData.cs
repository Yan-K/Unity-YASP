namespace YanK.Yasp
{
    // Anything that is saved with a version number. Every type counts its own versions, starting at 1. Data of a newer version than
    // this one stays untouched.
    internal interface IVersionedData
    {
        int DataVersion { get; set; }

        int CurrentDataVersion { get; }
    }
}
