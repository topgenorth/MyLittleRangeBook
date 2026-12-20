using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Shouldly;

namespace MyLittleRangeBook
{
    public class VersioningTests
    {
        static readonly string RepositoryRoot = FindRepositoryRoot();
        static readonly string VersioningFixture = Path.Combine(RepositoryRoot,
                                                               "MyLittleRangeBook.Tests",
                                                               "VersioningFixture.proj");

        [Fact]
        public void TaggedGithubBuildUsesSemVerAndIncludesRunAttempt()
        {
            using TestRepository repository = new();
            repository.Tag("v1.2.3");

            VersionMetadata version = GetVersion(repository.Path,
                                                 isGitHubActions: true,
                                                 githubRef: "refs/tags/v1.2.3");
            string expected = $"1.2.3+{repository.Head[..7]}.run.57.attempt.2";

            version.Version.ShouldBe(expected);
            version.InformationalVersion.ShouldBe(expected);
            version.AssemblyVersion.ShouldBe("1.2.3.57");
            version.FileVersion.ShouldBe("1.2.3.57");
        }

        [Fact]
        public void UntaggedGithubBuildUsesHighestStableTagReachableFromHead()
        {
            using TestRepository repository = new();
            repository.Tag("v1.2.3");
            string mainBranch = repository.CurrentBranch;

            repository.RunGit("branch", "unrelated");
            repository.RunGit("checkout", "--quiet", "unrelated");
            repository.Commit("unrelated branch");
            repository.Tag("v99.0.0");

            repository.RunGit("checkout", "--quiet", mainBranch);
            repository.Commit("reachable release");
            repository.Tag("v1.10.0");
            repository.Commit("development commit");

            VersionMetadata version = GetVersion(repository.Path,
                                                 isGitHubActions: true,
                                                 githubRef: $"refs/heads/{mainBranch}");
            string expected = $"1.10.0-dev+{repository.Head[..7]}.run.57.attempt.2";

            version.Version.ShouldBe(expected);
            version.AssemblyVersion.ShouldBe("1.10.0.57");
            version.FileVersion.ShouldBe("1.10.0.57");
        }

        [Fact]
        public void LocalBuildUsesLocalPrereleaseAndMarksDirtyWorkingTree()
        {
            using TestRepository repository = new();
            repository.Tag("v1.2.3");
            string expectedClean = $"1.2.3-local+{repository.Head[..7]}.local";

            VersionMetadata cleanVersion = GetVersion(repository.Path, isGitHubActions: false);

            cleanVersion.Version.ShouldBe(expectedClean);
            cleanVersion.AssemblyVersion.ShouldBe("1.2.3.0");
            cleanVersion.FileVersion.ShouldBe("1.2.3.0");

            repository.MakeDirty();
            VersionMetadata dirtyVersion = GetVersion(repository.Path, isGitHubActions: false);

            dirtyVersion.Version.ShouldBe(expectedClean + ".dirty");
        }

        [Fact]
        public void MissingReachableStableTagUsesZeroVersionBase()
        {
            using TestRepository repository = new();
            repository.Tag("v2.0.0-rc.1");

            VersionMetadata version = GetVersion(repository.Path,
                                                 isGitHubActions: true,
                                                 githubRef: $"refs/heads/{repository.CurrentBranch}");

            version.Version.ShouldBe($"0.0.0-dev+{repository.Head[..7]}.run.57.attempt.2");
            version.AssemblyVersion.ShouldBe("0.0.0.57");
        }

        [Fact]
        public void GithubRunNumberAboveDotNetVersionLimitFailsClearly()
        {
            using TestRepository repository = new();
            VersionTargetResult result = RunVersionTarget(repository.Path,
                                                          isGitHubActions: true,
                                                          githubRef: $"refs/heads/{repository.CurrentBranch}",
                                                          runNumber: "65535");

            result.ExitCode.ShouldNotBe(0);
            result.Output.ShouldContain("GITHUB_RUN_NUMBER cannot exceed 65534");
        }

        [Fact]
        public void CompiledAssemblyContainsSemVerAndNumericVersionAttributes()
        {
            Assembly assembly = typeof(AssemblyExtensions).Assembly;
            string informationalVersion = AssemblyExtensions.GetAssemblyVersionInformation(assembly);
            string assemblyVersion = assembly.GetName().Version!.ToString();
            string fileVersion = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()!.Version;

            informationalVersion.ShouldContain("+");
            informationalVersion.Split('+')[1].Split('.').Length.ShouldBeGreaterThan(1);
            assemblyVersion.Split('.').Length.ShouldBe(4);
            fileVersion.ShouldBe(assemblyVersion);
        }

        static VersionMetadata GetVersion(string repositoryPath, bool isGitHubActions, string githubRef = "")
        {
            VersionTargetResult result = RunVersionTarget(repositoryPath, isGitHubActions, githubRef);
            result.ExitCode.ShouldBe(0, result.Output);

            using JsonDocument document = JsonDocument.Parse(result.Output);
            JsonElement properties = document.RootElement.GetProperty("Properties");
            return new VersionMetadata(properties.GetProperty("Version").GetString()!,
                                       properties.GetProperty("AssemblyVersion").GetString()!,
                                       properties.GetProperty("FileVersion").GetString()!,
                                       properties.GetProperty("InformationalVersion").GetString()!);
        }

        static VersionTargetResult RunVersionTarget(string repositoryPath,
                                                    bool isGitHubActions,
                                                    string githubRef = "",
                                                    string runNumber = "57",
                                                    string runAttempt = "2")
        {
            ProcessStartInfo startInfo = new("dotnet")
            {
                WorkingDirectory = RepositoryRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("msbuild");
            startInfo.ArgumentList.Add(VersioningFixture);
            startInfo.ArgumentList.Add("-target:MlrbComputeVersion");
            startInfo.ArgumentList.Add("-getProperty:Version,AssemblyVersion,FileVersion,InformationalVersion");
            startInfo.ArgumentList.Add("-nologo");
            startInfo.ArgumentList.Add("-v:q");
            startInfo.ArgumentList.Add($"-p:MlrbVersioningRepositoryPath={repositoryPath}");
            startInfo.ArgumentList.Add($"-p:MlrbVersioningIsGitHubActions={(isGitHubActions ? "true" : "false")}");
            startInfo.ArgumentList.Add($"-p:MlrbVersioningGitHubRef={githubRef}");
            startInfo.ArgumentList.Add($"-p:MlrbVersioningRunNumber={runNumber}");
            startInfo.ArgumentList.Add($"-p:MlrbVersioningRunAttempt={runAttempt}");

            using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start dotnet.");
            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();

            return new VersionTargetResult(process.ExitCode, output + error);
        }

        static string FindRepositoryRoot()
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.targets")) &&
                    File.Exists(Path.Combine(directory.FullName, "MyLittleRangeBook.Tests", "MyLittleRangeBook.Tests.csproj")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Could not find the MyLittleRangeBook source root for versioning tests.");
        }

        sealed record VersionMetadata(string Version, string AssemblyVersion, string FileVersion, string InformationalVersion);

        sealed record VersionTargetResult(int ExitCode, string Output);

        sealed class TestRepository : IDisposable
        {
            readonly string _versionFilePath;

            public TestRepository()
            {
                string testRoot = System.IO.Path.Combine(AppContext.BaseDirectory, "VersioningTestRepositories");
                Directory.CreateDirectory(testRoot);
                Path = System.IO.Path.Combine(testRoot, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);

                RunGit("init", "--quiet");
                RunGit("config", "user.name", "Versioning Tests");
                RunGit("config", "user.email", "versioning-tests@example.invalid");
                _versionFilePath = System.IO.Path.Combine(Path, "version.txt");
                Commit("initial");
                CurrentBranch = RunGit("branch", "--show-current");
            }

            public string Path { get; }

            public string CurrentBranch { get; }

            public string Head => RunGit("rev-parse", "HEAD");

            public void Commit(string content)
            {
                File.WriteAllText(_versionFilePath, content);
                RunGit("add", "version.txt");
                RunGit("commit", "--quiet", "-m", content);
            }

            public void Tag(string tag) => RunGit("tag", tag);

            public void MakeDirty() => File.AppendAllText(_versionFilePath, " dirty");

            public string RunGit(params string[] arguments)
            {
                ProcessStartInfo startInfo = new("git")
                {
                    WorkingDirectory = Path,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                foreach (string argument in arguments)
                {
                    startInfo.ArgumentList.Add(argument);
                }

                using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start git.");
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException($"git {string.Join(" ", arguments)} failed: {error}");
                }

                return output.Trim();
            }

            public void Dispose()
            {
                if (Directory.Exists(Path))
                {
                    foreach (string entry in Directory.EnumerateFileSystemEntries(Path, "*", SearchOption.AllDirectories))
                    {
                        FileAttributes attributes = File.GetAttributes(entry);
                        if ((attributes & FileAttributes.ReadOnly) != 0)
                        {
                            File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
                        }
                    }

                    Directory.Delete(Path, recursive: true);
                }
            }
        }
    }
}