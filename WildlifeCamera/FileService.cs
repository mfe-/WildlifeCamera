using System;
using System.Threading.Tasks;
using Windows.Storage;

namespace WildlifeCamera
{
    public static class FileService
    {
        public static async Task<StorageFile> GenerateStorageFile()
        {
            StorageFolder storageFolder = KnownFolders.PicturesLibrary;
            StorageFile storageFile = await storageFolder.CreateFileAsync($"{DateTime.Now.Year}.{DateTime.Now.Month}.{DateTime.Now.Day}-{DateTime.Now.Minute}.{DateTime.Now.Second}.jpg", CreationCollisionOption.GenerateUniqueName);
            return storageFile;
        }
    }
}
