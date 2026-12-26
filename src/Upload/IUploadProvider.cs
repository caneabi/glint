namespace Glint
{
    interface IUploadProvider { string Upload(Destination d, byte[] data, string name, string mime); }
}
