using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PlanetIO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Android;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.U2D;
using UnityEngine.AddressableAssets.Android;
using UnityEngine;
using UnityEngine.U2D;

namespace PlanetIO.Tests
{
	public sealed class ProjectConfigurationTests
	{
		[TestCase("Assets/_Project/Scenes/Boot.unity")]
		[TestCase("Assets/_Project/Scenes/MainMenu.unity")]
		[TestCase("Assets/_Project/Scenes/Game.unity")]
		[TestCase("Assets/_Project/Prefabs/Actors/Player.prefab")]
		public void SceneAndPlayerScripts_ResolveToCompiledTypes(string assetPath)
		{
			foreach (Match match in Regex.Matches(
					File.ReadAllText(assetPath),
					@"m_Script: \{fileID: 11500000, guid: ([a-f0-9]{32})"
				))
			{
				string scriptPath = AssetDatabase.GUIDToAssetPath(match.Groups[1].Value);
				MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath);
				Assert.That(script, Is.Not.Null, $"Missing script {match.Groups[1].Value} in {assetPath}");
				Assert.That(script.GetClass(), Is.Not.Null, $"Uncompiled script {scriptPath} in {assetPath}");
			}
		}

		private static readonly string[] StreamingMusicPaths =
		{
			"Assets/_Project/Audio/Music/MenuTheme.ogg",
			"Assets/_Project/Audio/Music/GameTheme.ogg",
			"Assets/_Project/Audio/Music/ExplorationTheme.ogg",
			"Assets/_Project/Audio/Music/StellerDreams.ogg"
		};

		[Test]
		public void EnemyPool_AlwaysProvidesMinimumOpponentCount()
		{
			GameObject gameObject = new("EnemyPoolTest");
			try
			{
				EnemyPool pool = gameObject.AddComponent<EnemyPool>();
				SerializedObject serializedPool = new(pool);
				serializedPool.FindProperty("_capacity").intValue = 1;
				serializedPool.ApplyModifiedPropertiesWithoutUndo();

				Assert.That(
					pool.Capacity,
					Is.GreaterThanOrEqualTo(EnemyPool.MinimumOpponentCount)
				);
			}
			finally
			{
				Object.DestroyImmediate(gameObject);
			}
		}

		[Test]
		public void DefaultNetworkPrefabs_HasNoMissingReferences()
		{
			Object prefabsList = AssetDatabase.LoadMainAssetAtPath("Assets/DefaultNetworkPrefabs.asset");
			Assert.That(prefabsList, Is.Not.Null);

			SerializedProperty entries =
				new SerializedObject(prefabsList).FindProperty("List");
			Assert.That(entries, Is.Not.Null);
			Assert.That(entries.arraySize, Is.GreaterThan(0));

			for (int index = 0; index < entries.arraySize; index++)
			{
				Object prefab = entries
					.GetArrayElementAtIndex(index)
					.FindPropertyRelative("Prefab")
					.objectReferenceValue;

				Assert.That(
					prefab,
					Is.Not.Null,
					$"Network prefab at index {index} is missing."
				);
			}
		}

		[TestCase("Assets/_Project/Scenes/Game.unity")]
		[TestCase("Assets/_Project/Scenes/MainMenu.unity")]
		public void SceneLifetimeScope_UsesApplicationParent(string scenePath)
		{
			Assert.That(File.Exists(scenePath), Is.True, scenePath);

			string sceneYaml = File.ReadAllText(scenePath);
			StringAssert.Contains(
				"TypeName: PlanetIO.Bootstrap.ApplicationLifetimeScope",
				sceneYaml,
				scenePath
			);
		}

		[Test]
		public void Addressables_AudioGroupIsConfiguredForLocalPreload()
		{
			AddressableAssetSettings settings =
				AddressableAssetSettingsDefaultObject.Settings;
			Assert.That(settings, Is.Not.Null);

			AddressableAssetGroup group =
				settings.FindGroup("PlanetIO_Audio");
			Assert.That(group, Is.Not.Null);
			BundledAssetGroupSchema bundled =
				group.GetSchema<BundledAssetGroupSchema>();
			Assert.That(bundled, Is.Not.Null);
			Assert.That(bundled.IsEnabled, Is.True);
			PlayAssetDeliverySchema delivery =
				group.GetSchema<PlayAssetDeliverySchema>();
			Assert.That(delivery, Is.Not.Null);
			Assert.That(delivery.AssetPackDeliveryType, Is.EqualTo(DeliveryType.InstallTime));
			Assert.That(group.entries, Is.Not.Empty);
			Assert.That(
				group.entries.Select(entry => entry.address),
				Is.EquivalentTo(new[] { "audio/menu-theme", "audio/game-theme" })
			);
			Assert.That(
				group.entries.All(entry => entry.labels.Contains("audio") &&
					entry.labels.Contains("preload")
				),
				Is.True
			);
		}

		[Test]
		public void Addressables_FastFollowGroupContainsOptionalMusicOnly()
		{
			AddressableAssetSettings settings =
				AddressableAssetSettingsDefaultObject.Settings;
			Assert.That(settings, Is.Not.Null);
			AddressableAssetGroup group =
				settings.FindGroup("PlanetIO_Audio_FastFollow");
			Assert.That(group, Is.Not.Null);
			PlayAssetDeliverySchema delivery =
				group.GetSchema<PlayAssetDeliverySchema>();
			Assert.That(delivery, Is.Not.Null);
			Assert.That(delivery.AssetPackDeliveryType, Is.EqualTo(DeliveryType.FastFollow));
			Assert.That(
				group.entries.Select(entry => entry.address),
				Is.EquivalentTo(new[]
				{
					"audio/steller-dreams",
					"audio/exploration-theme",
					"audio/space-echo",
					"audio/outer-space-loop",
					"audio/cipher"
				})
			);
			Assert.That(
				group.entries.All(entry => entry.labels.Contains("audio") &&
					!entry.labels.Contains("preload")
				),
				Is.True
			);
		}

		[Test]
		public void Addressables_AllNonEmptyGroupsUsePadBundledSchemas()
		{
			AddressableAssetSettings settings =
				AddressableAssetSettingsDefaultObject.Settings;
			Assert.That(settings, Is.Not.Null);
			AddressableAssetGroup fastFollowGroup =
				settings.FindGroup("PlanetIO_Audio_FastFollow");
			Assert.That(fastFollowGroup, Is.Not.Null);

			foreach (AddressableAssetGroup group in settings.groups)
			{
				if (group.entries.Count == 0)
				{
					continue;
				}

				ContentDirectoryGroupSchema contentDirectory =
					group.GetSchema<ContentDirectoryGroupSchema>();
				Assert.That(contentDirectory == null || !contentDirectory.IsEnabled, Is.True, group.Name);

				BundledAssetGroupSchema bundled =
					group.GetSchema<BundledAssetGroupSchema>();
				Assert.That(bundled, Is.Not.Null, group.Name);
				Assert.That(bundled.IsEnabled, Is.True, group.Name);

				PlayAssetDeliverySchema delivery =
					group.GetSchema<PlayAssetDeliverySchema>();
				Assert.That(delivery, Is.Not.Null, group.Name);
				DeliveryType expectedDelivery =
					group == fastFollowGroup ? DeliveryType.FastFollow : DeliveryType.InstallTime;
				Assert.That(delivery.AssetPackDeliveryType, Is.EqualTo(expectedDelivery), group.Name);
			}
		}

		[Test]
		public void AndroidRelease_UsesApi36Il2CppAndArm64()
		{
			Assert.That(
				PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
				Is.EqualTo("com.rd.planetio")
			);
			Assert.That(
				PlayerSettings.Android.targetSdkVersion,
				Is.EqualTo(AndroidSdkVersions.AndroidApiLevel36)
			);
			Assert.That(
				PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android),
				Is.EqualTo(ScriptingImplementation.IL2CPP)
			);
			Assert.That(
				PlayerSettings.Android.targetArchitectures.HasFlag(AndroidArchitecture.ARM64),
				Is.True
			);
			Assert.That(
				PlayerSettings.allowedAutorotateToPortrait,
				Is.False
			);
			Assert.That(
				PlayerSettings.allowedAutorotateToPortraitUpsideDown,
				Is.False
			);
		}

		[Test]
		public void LongMusicTracks_AreStreamedInBackground()
		{
			foreach (string assetPath in StreamingMusicPaths)
			{
				AudioImporter importer =
					AssetImporter.GetAtPath(assetPath) as AudioImporter;

				Assert.That(
					importer,
					Is.Not.Null,
					$"Audio importer is missing for {assetPath}."
				);
				Assert.That(
					importer.defaultSampleSettings.loadType,
					Is.EqualTo(AudioClipLoadType.Streaming),
					assetPath
				);
				Assert.That(
					importer.defaultSampleSettings.preloadAudioData,
					Is.False,
					assetPath
				);
				Assert.That(
					importer.loadInBackground,
					Is.True,
					assetPath
				);
			}
		}

		[Test]
		public void MobileControlTexture_IsLimitedTo512Pixels()
		{
			const string assetPath =
				"Assets/_Project/Art/UI/Buttons/AtlasSources/AccelerationButton/TriangleImg.png";
			TextureImporter importer =
				AssetImporter.GetAtPath(assetPath) as TextureImporter;

			Assert.That(importer, Is.Not.Null);
			Assert.That(
				importer.maxTextureSize,
				Is.LessThanOrEqualTo(512)
			);
		}

		[Test]
		public void GameplayAtlas_IncludesFoodFolder()
		{
			SpriteAtlas atlas =
				AssetDatabase.LoadAssetAtPath<SpriteAtlas>("Assets/_Project/Art/Atlases/Gameplay.spriteatlasv2");
			Assert.That(atlas, Is.Not.Null);
			Assert.That(
				atlas.GetPackables().Select(AssetDatabase.GetAssetPath),
				Does.Contain("Assets/_Project/Art/World/Foods")
			);
		}

		[TestCase("Assets/_Project/Art/Atlases/Gameplay.spriteatlasv2", 2048, TextureImporterFormat.ETC2_RGBA8)]
		[TestCase("Assets/_Project/Art/Atlases/Controls.spriteatlasv2", 1024, TextureImporterFormat.RGBA32)]
		public void SpriteAtlas_IsPackedForAndroid(
			string assetPath,
			int maximumTextureSize,
			TextureImporterFormat expectedFormat
		)
		{
			SpriteAtlas atlas =
				AssetDatabase.LoadAssetAtPath<SpriteAtlas>(assetPath);

			Assert.That(atlas, Is.Not.Null);
			Assert.That(atlas.GetPackables(), Is.Not.Empty);

			SpriteAtlasImporter importer = AssetImporter.GetAtPath(assetPath) as SpriteAtlasImporter;
			Assert.That(importer, Is.Not.Null);
			Assert.That(importer.includeInBuild, Is.True);
			Assert.That(importer.textureSettings.generateMipMaps, Is.True);
			Assert.That(importer.textureSettings.filterMode, Is.EqualTo(FilterMode.Trilinear));
			TextureImporterPlatformSettings androidSettings =
				importer.GetPlatformSettings("Android");
			Assert.That(androidSettings.overridden, Is.True);
			Assert.That(
				androidSettings.maxTextureSize,
				Is.EqualTo(maximumTextureSize)
			);
			Assert.That(
				androidSettings.format,
				Is.EqualTo(expectedFormat)
			);
		}
	}
}