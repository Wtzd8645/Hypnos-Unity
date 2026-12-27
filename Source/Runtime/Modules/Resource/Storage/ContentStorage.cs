using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class ContentStorage
    {
        private static string CheckedHash(string hash)
        {
            return ContentHash.IsValid(hash) ? hash : throw new ArgumentException($"Invalid content hash '{hash}'.");
        }

        private static bool Matches(string path, ContentFile file)
        {
            using FileStream stream = File.OpenRead(path);
            return stream.Length == file.Size && ContentHash.Compute(stream) == file.Hash;
        }

        private static ResourceResult<ContentManifest> ParseManifest(string versionId, byte[] bytes)
        {
            ResourceResult<ContentManifest> result = ContentManifest.Read(bytes);
            return result.IsSuccess && result.Value.VersionId != versionId
                ? new ResourceResult<ContentManifest>(ResourceFailureReason.FileDamaged)
                : result;
        }

        private readonly Dictionary<string, UniTaskCompletionSource<ResourceResult<string>>> copies =
            new Dictionary<string, UniTaskCompletionSource<ResourceResult<string>>>(StringComparer.Ordinal);
        private readonly HashSet<string> builtInFiles = new HashSet<string>(StringComparer.Ordinal);
        private readonly string root;
        private readonly IInstallerContent installer;
        private readonly IStorageFiles files;

        public ContentManifest BuiltInManifest { get; private set; }

        public ContentStorage(string directory, IInstallerContent installer, IStorageFiles files = null)
        {
            root = Path.Combine(directory, "Hypnos.Resource");
            this.installer = installer;
            this.files = files ?? new StorageFiles();
        }

        public bool IsLocal(string hash) => GetLocation(hash) != null;
        private string Completed(string hash) => Path.Combine(root, "completed", CheckedHash(hash));
        private string Partial(string hash) => Path.Combine(root, "partial", CheckedHash(hash));

        public string GetLocation(string hash)
        {
            string path = Completed(hash);
            if (File.Exists(path))
            {
                return path;
            }
            return builtInFiles.Contains(hash) && !File.Exists(DamageMarker(hash)) ? installer.GetLocation(hash) : null;
        }

        public bool HasPartial(string hash) => File.Exists(Partial(hash));

        public long GetPartialLength(string hash)
        {
            FileInfo info = new FileInfo(Partial(hash));
            return info.Exists ? info.Length : 0;
        }

        // The caller owns the stream. Translate disk-full IOExceptions from open, write
        // and close with StorageErrors.IsInsufficientSpace at the download boundary.
        public Stream OpenPartial(string hash, long offset)
        {
            string path = Partial(hash);
            if (offset < 0 || (offset != 0 && offset != GetPartialLength(hash)))
            {
                throw new ArgumentException($"Invalid offset {offset} for '{hash}'.");
            }
            return files.OpenWrite(path, offset == 0 ? FileMode.Create : FileMode.Append);
        }

        public void DiscardPartial(string hash)
        {
            string path = Partial(hash);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        // Check length before committing. Short transfers remain resumable until discarded by the downloader.
        public ResourceFailureReason CommitPartial(ContentFile file) => Commit(Partial(file.Hash), file);

        private ResourceFailureReason Commit(string path, ContentFile file)
        {
            try
            {
                if (!Matches(path, file))
                {
                    return ResourceFailureReason.FileDamaged;
                }

                files.Replace(path, Completed(file.Hash));
                return ResourceFailureReason.None;
            }
            catch (Exception error) when (StorageErrors.IsInsufficientSpace(error))
            {
                return ResourceFailureReason.InsufficientSpace;
            }
        }

        public async UniTask<ResourceFailureReason> ReadInstallerAsync()
        {
            byte[] bytes = await installer.ReadManifestAsync();
            if (bytes == null)
            {
                return ResourceFailureReason.None;
            }

            ResourceResult<ContentManifest> result = ContentManifest.Read(bytes);
            if (!result.IsSuccess)
            {
                return result.Failure;
            }
            byte[] list = await installer.ReadFileListAsync();
            if (list == null)
            {
                throw new InvalidDataException($"Missing file list for '{result.Value.VersionId}'.");
            }
            foreach (string hash in InstallerLayout.ReadFileList(list))
            {
                if (!result.Value.Files.ContainsKey(hash))
                {
                    throw new InvalidDataException($"Unknown built-in file '{hash}' in '{result.Value.VersionId}'.");
                }
                builtInFiles.Add(hash);
            }
            string damaged = Path.Combine(root, "damaged");
            if (Directory.Exists(damaged))
            {
                foreach (string marker in Directory.GetFiles(damaged))
                {
                    string hash = Path.GetFileName(marker);
                    if (builtInFiles.Contains(hash) && await VerifyLocationAsync(result.Value.Files[hash], installer.GetLocation(hash)))
                    {
                        File.Delete(marker);
                    }
                }
            }
            BuiltInManifest = result.Value;
            return ResourceFailureReason.None;
        }

        private ResourceFailureReason WriteAtomically(string path, byte[] bytes)
        {
            string temporary = path + ".tmp";
            try
            {
                FileStream stream = files.OpenWrite(temporary, FileMode.Create);
                try
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                catch (Exception error)
                {
                    StorageErrors.CloseAfterFailure(stream, error);
                    throw;
                }
                stream.Dispose();
                files.Replace(temporary, path);
                return ResourceFailureReason.None;
            }
            catch (Exception error) when (StorageErrors.IsInsufficientSpace(error))
            {
                return ResourceFailureReason.InsufficientSpace;
            }
        }

        private string ManifestPath(string versionId) => Path.Combine(root, "manifests", CheckedHash(versionId));

        public ResourceResult<ContentManifest> ReadManifest(string versionId)
        {
            string path = ManifestPath(versionId);
            if (BuiltInManifest?.VersionId == versionId)
            {
                return new ResourceResult<ContentManifest>(BuiltInManifest);
            }
            ResourceResult<ContentManifest> result = File.Exists(path) ? ParseManifest(versionId, File.ReadAllBytes(path)) : null;
            return result == null || result.Failure == ResourceFailureReason.FileDamaged
                ? new ResourceResult<ContentManifest>(ResourceFailureReason.ManifestNotFound)
                : result;
        }

        public ResourceFailureReason SaveManifest(string versionId, byte[] bytes)
        {
            string path = ManifestPath(versionId);
            ResourceResult<ContentManifest> result = ParseManifest(versionId, bytes);
            return result.IsSuccess ? WriteAtomically(path, bytes) : result.Failure;
        }

        private string ActivationPath() => Path.Combine(root, "activation");

        public string ReadActivation()
        {
            try
            {
                if (!File.Exists(ActivationPath()))
                {
                    return null;
                }
                string[] fields = File.ReadAllText(ActivationPath(), System.Text.Encoding.ASCII).Split('\n');
                if (fields.Length != 3 || !ContentHash.IsValid(fields[0]) ||
                    fields[1] != (BuiltInManifest?.VersionId ?? string.Empty))
                {
                    return null;
                }
                byte[] body = System.Text.Encoding.ASCII.GetBytes(fields[0] + "\n" + fields[1]);
                return ContentHash.Compute(body) == fields[2] ? fields[0] : null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public ResourceFailureReason WriteActivation(string versionId)
        {
            string body = CheckedHash(versionId) + "\n" + BuiltInManifest?.VersionId;
            string checksum = ContentHash.Compute(System.Text.Encoding.ASCII.GetBytes(body));
            return WriteAtomically(ActivationPath(), System.Text.Encoding.ASCII.GetBytes(body + "\n" + checksum));
        }

        public void Cleanup(ContentManifest current, IEnumerable<string> filesInUse, IEnumerable<string> versionsInUse)
        {
            HashSet<string> files = new HashSet<string>(current.Files.Keys, StringComparer.Ordinal);
            files.UnionWith(filesInUse);
            files.UnionWith(copies.Keys);
            HashSet<string> manifests = new HashSet<string>(versionsInUse, StringComparer.Ordinal) { current.VersionId };
            List<Exception> errors = new List<Exception>();
            RemoveUnused("completed", files);
            RemoveUnused("partial", files);
            RemoveUnused("manifests", manifests);
            if (errors.Count > 0)
            {
                throw new AggregateException($"Cleanup for '{current.VersionId}' failed.", errors);
            }

            void RemoveUnused(string area, HashSet<string> retained)
            {
                string directory = Path.Combine(root, area);
                if (!Directory.Exists(directory))
                {
                    return;
                }
                string[] paths;
                try
                {
                    paths = Directory.GetFiles(directory);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                    return;
                }
                foreach (string path in paths)
                {
                    string name = Path.GetFileName(path);
                    bool isCopy = area == "partial" && name.EndsWith(".copy", StringComparison.Ordinal);
                    bool isTemporary = area == "manifests" && name.EndsWith(".tmp", StringComparison.Ordinal);
                    string id = isCopy || isTemporary ? Path.GetFileNameWithoutExtension(path) : name;
                    bool isInUse = isCopy ? copies.ContainsKey(id) : retained.Contains(id);
                    if (!ContentHash.IsValid(id) || isInUse)
                    {
                        continue;
                    }
                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception error)
                    {
                        errors.Add(error);
                    }
                }
            }
        }

        public UniTask<ResourceResult<string>> GetFilePathAsync(ContentFile file)
        {
            string location = GetLocation(file.Hash);
            if (location == null)
            {
                return UniTask.FromResult(new ResourceResult<string>(ResourceFailureReason.NotDownloaded));
            }
            if (installer is not IPackagedInstallerContent source || location == Completed(file.Hash))
            {
                return UniTask.FromResult(new ResourceResult<string>(location));
            }
            if (!copies.TryGetValue(file.Hash, out UniTaskCompletionSource<ResourceResult<string>> copy))
            {
                copy = new UniTaskCompletionSource<ResourceResult<string>>();
                copies.Add(file.Hash, copy);
                CopyPackagedAsync(source, file, copy).Forget();
            }
            return copy.Task;
        }

        private async UniTask CopyPackagedAsync(IPackagedInstallerContent source, ContentFile file,
            UniTaskCompletionSource<ResourceResult<string>> copy)
        {
            ResourceResult<string> result;
            try
            {
                string path = Partial(file.Hash) + ".copy";
                FileStream destination = files.OpenWrite(path, FileMode.Create);
                try
                {
                    await source.CopyToAsync(file.Hash, destination);
                }
                catch (Exception error)
                {
                    StorageErrors.CloseAfterFailure(destination, error);
                    throw;
                }
                destination.Dispose();
                ResourceFailureReason failure = await UniTask.RunOnThreadPool(() => Commit(path, file));
                if (failure == ResourceFailureReason.FileDamaged)
                {
                    MarkDamaged(file.Hash);
                }
                result = failure == ResourceFailureReason.None ? new ResourceResult<string>(Completed(file.Hash))
                    : new ResourceResult<string>(failure);
            }
            catch (Exception error) when (StorageErrors.IsInsufficientSpace(error))
            {
                result = new ResourceResult<string>(ResourceFailureReason.InsufficientSpace);
            }
            catch (Exception error)
            {
                copies.Remove(file.Hash);
                copy.TrySetException(StorageErrors.WithFile(file.Hash, error));
                return;
            }
            copies.Remove(file.Hash);
            copy.TrySetResult(result);
        }

        public async UniTask<bool> VerifyAsync(ContentFile file)
        {
            string location = GetLocation(file.Hash);
            return location != null && await VerifyLocationAsync(file, location);
        }

        private async UniTask<bool> VerifyLocationAsync(ContentFile file, string location)
        {
            if (installer is not IPackagedInstallerContent source || location == Completed(file.Hash))
            {
                return await UniTask.RunOnThreadPool(() =>
                {
                    if (!File.Exists(location))
                    {
                        return false;
                    }
                    using FileStream stream = File.OpenRead(location);
                    return ContentHash.Compute(stream) == file.Hash;
                });
            }
            using SHA256 digest = SHA256.Create();
            using CryptoStream sink = new CryptoStream(Stream.Null, digest, CryptoStreamMode.Write);
            await source.CopyToAsync(file.Hash, sink);
            sink.FlushFinalBlock();
            return ContentHash.Format(digest.Hash) == file.Hash;
        }

        private string DamageMarker(string hash) => Path.Combine(root, "damaged", CheckedHash(hash));

        public void MarkDamaged(string hash)
        {
            string path = Completed(hash);
            if (builtInFiles.Contains(hash))
            {
                string marker = DamageMarker(hash);
                Directory.CreateDirectory(Path.GetDirectoryName(marker));
                File.WriteAllBytes(marker, Array.Empty<byte>());
            }
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
