using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MyAthenaeio.Utils
{
    internal static class JsonHelpers
    {
        public static bool TryParseObject(string json, out JObject? result)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(json))
                {
                    result = default;
                    return false;
                }

                string trimmedJson = json.Trim();
                if (!trimmedJson.StartsWith("{") || !trimmedJson.EndsWith("}"))
                {
                    result = default;
                    return false;
                }
                result = JObject.Parse(trimmedJson);
                return true;
            }
            catch
            {
                result = default;
                return false;
            }
        }
    }
}
