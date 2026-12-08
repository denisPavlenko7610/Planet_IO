using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace PlanetIO.Tests
{
	public sealed class RuntimeSourceRulesTests
	{
		private const string RuntimeRoot = "Assets/_Project/Runtime";
		private const string CoreRoot = "Assets/_Project/Runtime/Core";
		private const string RemovedSymbol = "DEVELOPMENT_BUILD";

		private static readonly string[] SceneLookups =
		{
			"FindObjectsByType",
			"FindFirstObjectByType",
			"FindAnyObjectByType",
			"FindObjectOfType",
			"GameObject.Find("
		};

		private static readonly string[] CoreForbiddenUsings =
		{
			"using Unity.Netcode",
			"using VContainer",
			"using UnityEngine.SceneManagement",
			"using Unity.Services"
		};

		[Test]
		public void RuntimeSources_DoNotRelyOnRemovedDevelopmentBuildSymbol()
		{
			string[] offenders = Directory
				.GetFiles(RuntimeRoot, "*.cs", SearchOption.AllDirectories)
				.Where(path => File.ReadAllText(path).Contains(RemovedSymbol))
				.ToArray();

			Assert.That(
				offenders,
				Is.Empty,
				$"{RemovedSymbol} is no longer defined by Unity {UnityEngine.Application.unityVersion}; " +
				"guarded code never compiles, so development builds fall into the release branch. " +
				"Use Debug.isDebugBuild at runtime.");
		}

		[Test]
		public void RuntimeSources_LookUpSceneObjectsOnlyToFindTheGameScope()
		{
			string[] offenders = Directory
				.GetFiles(RuntimeRoot, "*.cs", SearchOption.AllDirectories)
				.Where(path => !Path.GetFileName(path).Equals("NetworkObjectDependencyInjector.cs", StringComparison.Ordinal))
				.Where(path => SceneLookups.Any(lookup => File.ReadAllText(path).Contains(lookup)))
				.ToArray();

			Assert.That(
				offenders,
				Is.Empty,
				"Scene-wide lookups are slow and hide dependencies. Inject the owning pool, registry or service instead.");
		}

		[Test]
		public void CoreSources_DoNotDependOnNetworkingInjectionOrScenes()
		{
			string[] offenders = Directory
				.GetFiles(CoreRoot, "*.cs", SearchOption.AllDirectories)
				.Where(path => CoreForbiddenUsings.Any(usingLine => File.ReadAllText(path).Contains(usingLine)))
				.ToArray();

			Assert.That(
				offenders,
				Is.Empty,
				"Core holds pure rules and contracts. Keep Netcode, VContainer, scene and Unity Services code in outer layers.");
		}
	}
}
