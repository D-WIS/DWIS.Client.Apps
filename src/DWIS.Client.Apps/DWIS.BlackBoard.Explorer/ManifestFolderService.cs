using DWIS.API.DTO;
using DWIS.Client.ReferenceImplementation;

namespace DWIS.BlackBoard.Explorer
{
    /// <summary>
    /// Finds, reads, saves and injects the manifest files stored in a shared folder.
    /// The folder is set with the "ManifestFolder" setting (or the MANIFESTFOLDER environment variable).
    /// </summary>
    public class ManifestFolderService
    {
        public const string ResultSuffix = ".injection-result.json";

        private readonly IOPCUADWISClient _dwisClient;

        public string FolderPath { get; }

        public ManifestFolderService(IOPCUADWISClient dwisClient, IConfiguration configuration)
        {
            _dwisClient = dwisClient;
            string? folder = configuration["ManifestFolder"];
            if (string.IsNullOrWhiteSpace(folder))
            {
                folder = Path.Combine(AppContext.BaseDirectory, "manifests");
            }
            FolderPath = Path.GetFullPath(folder);
        }

        /// <summary>
        /// Lists the json files of the folder that can be read as a manifest. Injection result files are skipped.
        /// </summary>
        public List<string> GetManifestFileNames()
        {
            List<string> result = new();
            if (!Directory.Exists(FolderPath))
            {
                return result;
            }
            foreach (string path in Directory.EnumerateFiles(FolderPath, "*.json", SearchOption.TopDirectoryOnly))
            {
                string fileName = Path.GetFileName(path);
                if (fileName.EndsWith(ResultSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                try
                {
                    ManifestFile? manifest = ManifestFile.FromJsonString(File.ReadAllText(path));
                    if (LooksLikeManifest(manifest))
                    {
                        result.Add(fileName);
                    }
                }
                catch
                {
                    // not a manifest file: ignore it
                }
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        public ManifestFile? Load(string fileName)
        {
            ManifestFile? manifest = ManifestFile.FromJsonString(File.ReadAllText(GetSafePath(fileName)));
            if (manifest != null)
            {
                manifest.Provider ??= new InjectionProvider();
                manifest.InjectionInformation ??= new InjectionInformation();
                manifest.InjectedVariables ??= new List<InjectedVariable>();
                manifest.InjectedNodes ??= new List<InjectedNode>();
                manifest.InjectedReferences ??= new List<InjectedReference>();
                manifest.ProvidedVariables ??= new List<ProvidedVariable>();
                foreach (var reference in manifest.InjectedReferences)
                {
                    reference.Subject ??= new NodeIdentifier();
                    reference.Object ??= new NodeIdentifier();
                }
                foreach (var node in manifest.InjectedNodes)
                {
                    node.Fields ??= new List<Field>();
                }
            }
            return manifest;
        }

        public void Save(string fileName, ManifestFile manifest)
        {
            File.WriteAllText(GetSafePath(fileName), ManifestFile.ToJsonString(manifest));
        }

        /// <summary>
        /// Injects the manifest in the blackboard and writes the result next to the manifest file.
        /// Returns the result and the name of the result file.
        /// </summary>
        public async Task<(ManifestInjectionResult? result, string resultFileName)> InjectAsync(string fileName, ManifestFile manifest)
        {
            ManifestInjectionResult? result = await Task.Run(() => _dwisClient.Inject(manifest));
            string resultFileName = Path.GetFileNameWithoutExtension(fileName) + ResultSuffix;
            string content = result != null
                ? ManifestInjectionResult.ToJsonString(result)
                : "{ \"Success\": false }";
            await File.WriteAllTextAsync(GetSafePath(resultFileName), content);
            return (result, resultFileName);
        }

        private static bool LooksLikeManifest(ManifestFile? manifest)
        {
            return manifest != null &&
                (manifest.ManifestName != null
                || manifest.Provider != null
                || manifest.InjectionInformation != null
                || manifest.InjectedVariables != null
                || manifest.InjectedNodes != null
                || manifest.InjectedReferences != null
                || manifest.ProvidedVariables != null);
        }

        /// <summary>
        /// Makes sure the file stays inside the manifest folder.
        /// </summary>
        private string GetSafePath(string fileName)
        {
            string path = Path.GetFullPath(Path.Combine(FolderPath, Path.GetFileName(fileName)));
            if (!path.StartsWith(FolderPath, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Invalid file name: " + fileName);
            }
            return path;
        }
    }
}
