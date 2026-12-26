namespace Blanketmen.Hypnos.LocalStorage
{
    internal interface IRecordStore
    {
        StoredDataStatus Read(string key, out byte[] bytes);
        StoredDataWriteStatus Write(string key, byte[] bytes);
        StoredDataWriteStatus Delete(string key);
    }
}