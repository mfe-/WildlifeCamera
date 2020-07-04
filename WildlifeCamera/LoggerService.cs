using Get.the.solution.Image.Manipulation.ServiceBase;
using System.Collections.Generic;

namespace WildlifeCamera
{
    public class LoggerService : LoggerBaseService
    {
        public override void LogEvent(string eventName)
        {
            System.Diagnostics.Debug.WriteLine(eventName);
        }

        public override void LogEvent(string eventName, IDictionary<string, string> data)
        {
            System.Diagnostics.Debug.WriteLine(eventName);
            if (data != null)
            {
                foreach (var item in data)
                {
                    LogEvent($"{item.Key}:{item.Value}");
                }
            }
        }
    }
}
