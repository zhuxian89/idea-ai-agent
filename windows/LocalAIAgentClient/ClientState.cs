using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;

namespace LocalAIAgentClient
{
    [DataContract]
    internal sealed class SavedTab
    {
        [DataMember] public string account;
        [DataMember] public string node;
        [DataMember(EmitDefaultValue = false)] public bool active;

        internal Uri Address()
        {
            if (string.IsNullOrEmpty(account) || string.IsNullOrEmpty(node)) return null;
            var uri = new Uri(Routes.Relay, "n/" + Uri.EscapeDataString(node) + "/");
            return Routes.Node(uri) == node ? uri : null;
        }
    }

    internal static class ClientState
    {
        internal static T Read<T>(string path) where T : class
        {
            try {
                using (var file = File.OpenRead(path))
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(file);
            } catch (FileNotFoundException) { return null; }
            catch (Exception ex) when (ex is SerializationException || ex is XmlException || ex is IOException || ex is UnauthorizedAccessException) {
                ClientLog.Write(Path.GetDirectoryName(path), "读取 " + Path.GetFileName(path), ex);
                return null;
            }
        }

        internal static void Save<T>(string path, T value)
        {
            try {
                var temp = path + ".new";
                using (var file = File.Create(temp))
                    new DataContractJsonSerializer(typeof(T)).WriteObject(file, value);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is SerializationException || ex is XmlException) {
                ClientLog.Write(Path.GetDirectoryName(path), "保存 " + Path.GetFileName(path), ex);
            }
        }
    }
}
