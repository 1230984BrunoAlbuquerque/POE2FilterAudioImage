using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;

namespace POE2FilterAudioImage {
    public static class Profiles {
        public static bool IsImage(string name) {
            return new[]{".gif",".png",".jpg",".jpeg"}.Contains(Path.GetExtension(name).ToLowerInvariant());
        }
        public static void Export(string path, List<Alert> alerts, string images) {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) {
                using (var data = zip.CreateEntry("profile.json").Open())
                    new DataContractJsonSerializer(typeof(List<Alert>)).WriteObject(data, alerts);
                foreach (var name in alerts.Select(a=>a.Media).Distinct(StringComparer.OrdinalIgnoreCase)) {
                    if (name != Path.GetFileName(name) || !IsImage(name)) throw new InvalidDataException();
                    zip.CreateEntryFromFile(Path.Combine(images,name),"images/"+name);
                }
            }
        }
    }
}
