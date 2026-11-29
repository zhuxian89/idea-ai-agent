using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace LocalAIAgentClient
{
    [DataContract]
    internal sealed class Host
    {
        [DataMember] public int protocol { get; set; }
        [DataMember] public string url { get; set; }
        [DataMember] public string mode { get; set; }
        [DataMember] public string remote_url { get; set; }
        [DataMember] public string token { get; set; }
        internal Uri Origin => Routes.Loopback(url);
    }

    internal sealed class LocalDiscovery
    {
        internal readonly string DirectoryPath;
        private readonly string installDirectory;
        private readonly bool useInstallRecord;
        internal LocalDiscovery(string directoryPath, string defaultPrefix, string prefixOverride = null)
        {
            DirectoryPath = directoryPath;
            useInstallRecord = string.IsNullOrEmpty(prefixOverride);
            installDirectory = useInstallRecord ? defaultPrefix : prefixOverride;
        }

        private T ReadRecord<T>(string name) where T : class
        {
            try {
                using (var file = new FileStream(Path.Combine(DirectoryPath, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var text = new StreamReader(file)) {
                    string json = text.ReadToEnd().TrimEnd();
                    // The Framework deserializer accepts EOF in place of the closing brace on a partial write.
                    if (!json.EndsWith("}", StringComparison.Ordinal)) return null;
                    using (var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), XmlDictionaryReaderQuotas.Max)) {
                        var record = (T)new DataContractJsonSerializer(typeof(T)).ReadObject(reader);
                        reader.MoveToContent();
                        return reader.EOF ? record : null;
                    }
                }
            } catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (SerializationException) { return null; }
            catch (XmlException) { return null; }
        }

        internal Host Read()
        {
            var host = ReadRecord<Host>("host.json");
            return host != null && host.protocol == 1 && host.mode == "standalone" && host.Origin != null &&
                !string.IsNullOrWhiteSpace(host.token) && (string.IsNullOrEmpty(host.remote_url) || Routes.Loopback(host.remote_url) != null)
                ? host : null;
        }

        [DataContract]
        private sealed class Installation { [DataMember] public string executable { get; set; } }
        internal string Executable()
        {
            const string name = "local-ai-agent.exe";
            if (useInstallRecord) {
                var path = ReadRecord<Installation>("installation.json")?.executable;
                if (File.Exists(path) && Path.IsPathRooted(path) && string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase)) return path;
            }
            var executable = Path.Combine(installDirectory, name);
            return File.Exists(executable) ? executable : null;
        }
    }
}
