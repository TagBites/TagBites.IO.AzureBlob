namespace TagBites.IO.AzureBlob.Utils;

internal static class PathUtils
{
    public static string ToBlobName(string fullName, char directorySeparator) => fullName.TrimStart(directorySeparator);
    public static string CombineFullName(string parentFullName, string childName, char directorySeparator) => parentFullName.TrimEnd(directorySeparator) + directorySeparator + childName;
    public static string GetCorrectDirectoryFullName(string directoryFullName, char directorySeparator)
    {
        var name = ToBlobName(directoryFullName, directorySeparator).TrimEnd(directorySeparator);
        return name.Length == 0 ? name : name + directorySeparator;
    }
}
