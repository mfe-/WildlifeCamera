using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Windows.Storage;

namespace WildlifeCamera
{
    public class SettingsService
    {
        private readonly string _xmlFilePath;
        private readonly string _xmlName = "SettingsService.xml";

        public SettingsService()
        {
            //_xmlFilePath = $"{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) }\\{DrugService.FileName}";
        }
        public SettingsService(string xmlFilePath) : this()
        {
            _xmlFilePath = xmlFilePath;
        }
    }
}
