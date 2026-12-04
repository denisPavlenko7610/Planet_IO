using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RD.Settings;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace PlanetIO.Tests
{
	public sealed partial class GameFlowTests
	{
		[UnityTest, SharedWorld, Timeout(45000)]
		public IEnumerator Combat_RequiresSustainedContactAndRestartsAfterEscape()
		{
			yield return StartSharedMoonGame();
			Player hunter = PrepareMoonPlayer();
			Enemy prey = Object.FindObjectsByType<Enemy>(FindObjectsInactive.Exclude).First();
			StopCaptureActors(hunter, prey);
			hunter.Capacity = 0.33f;
			prey.Capacity = 0.3f;
			PlaceCaptureActor(prey, hunter.transform.position);
			yield return new WaitForSeconds(0.55f);

			Assert.That(prey.IsBeingCaptured, Is.False, "A 1.1 mass ratio must not start a capture.");
			Assert.That(prey.Capacity, Is.EqualTo(0.3f).Within(1e-4f));

			hunter.Capacity = 0.39f;
			yield return new WaitForSeconds(0.2f);
			Assert.That(prey.IsBeingCaptured, Is.True);
			Assert.That(prey.Capacity, Is.EqualTo(0.3f).Within(1e-4f));

			PlaceCaptureActor(prey, (Vector2)hunter.transform.position + Vector2.right * 6f);
			yield return new WaitForFixedUpdate();
			yield return new WaitForFixedUpdate();
			Assert.That(prey.IsBeingCaptured, Is.False);

			PlaceCaptureActor(prey, hunter.transform.position);
			yield return new WaitForSeconds(0.2f);
			Assert.That(prey.IsBeingCaptured, Is.False, "A clean escape grants a recovery window.");
			yield return new WaitForSeconds(0.25f);
			Assert.That(prey.IsBeingCaptured, Is.True);
			Assert.That(prey.Capacity, Is.EqualTo(0.3f).Within(1e-4f), "The first contact cannot count toward a retry.");

			yield return WaitUntil(() => Mathf.Approximately(prey.Capacity, prey.InitialCapacity), 2f);
			Assert.That(prey.Capacity, Is.EqualTo(prey.InitialCapacity).Within(1e-4f));
		}

		[UnityTest, SharedWorld, Timeout(45000)]
		public IEnumerator Combat_TargetMoonStrikeInterruptsCaptureEvenAtTripleMass()
		{
			yield return StartSharedMoonGame();
			Player prey = PrepareMoonPlayer();
			Enemy hunter = Object.FindObjectsByType<Enemy>(FindObjectsInactive.Exclude).First();
			StopCaptureActors(prey, hunter);
			prey.Capacity = 0.4f;
			hunter.Capacity = 1.2f;
			SetMoonField(prey, "_moonStepTimer", 5f);
			SetMoonField(hunter, "_moonStepTimer", 5f);
			SetMoonField(prey, "_clashStepTimer", 5f);
			SetMoonField(hunter, "_clashStepTimer", 5f);
			yield return new WaitForSeconds(0.6f);
			PlaceCaptureActor(hunter, prey.transform.position);
			yield return WaitUntil(() => prey.IsBeingCaptured, 0.25f);
			Assert.That(prey.IsBeingCaptured, Is.True);

			MethodInfo strike = typeof(PlanetBody).GetMethod("TryReceiveStrike",
				BindingFlags.Instance | BindingFlags.NonPublic);
			SetMoonField(hunter, "_moonImmunityRemaining", 0f);
			object[] args = { prey, (Vector2)prey.transform.position, 1f, PlanetBody.DamageSource.Moon, 0f };
			Assert.That(strike.Invoke(hunter, args), Is.EqualTo(true));
			Assert.That(prey.IsBeingCaptured, Is.False);
			yield return new WaitForSeconds(0.17f);
			Assert.That(prey.IsBeingCaptured, Is.False);
			Assert.That(prey.IsDefeated, Is.False);
		}

		[UnityTest, SharedWorld, Timeout(45000)]
		public IEnumerator Combat_PlayerBoostEscapesBeforeTripleMassHunterCanFinish()
		{
			yield return StartSharedMoonGame();
			Player prey = PrepareMoonPlayer();
			Enemy hunter = Object.FindObjectsByType<Enemy>(FindObjectsInactive.Exclude).First();
			StopCaptureActors(prey, hunter);
			prey.Capacity = 0.3f;
			hunter.Capacity = 0.9f;
			SetMoonField(hunter, "_moonStepTimer", 5f);
			yield return new WaitForSeconds(0.6f);

			PlayerMovement movement = prey.GetComponent<PlayerMovement>();
			Vector2 escape = movement.Direction;
			float depth = prey.BodyRadius + hunter.BodyRadius - 0.9f;
			PlaceCaptureActor(hunter, (Vector2)prey.transform.position - escape * depth);
			yield return new WaitForSeconds(0.12f);
			Assert.That(prey.IsBeingCaptured, Is.True);
			Assert.That(prey.transform.Find("CaptureRing").GetComponent<SpriteRenderer>().enabled, Is.True);

			movement.SetDirection(escape);
			movement.enabled = true;
			MethodInfo boost = typeof(PlayerMovement).GetMethod("OnBoostChanged", BindingFlags.Instance | BindingFlags.NonPublic);
			boost.Invoke(movement, new object[] { true });
			yield return WaitUntil(() => !prey.IsBeingCaptured, 1f);

			Assert.That(prey.IsBeingCaptured, Is.False);
			Assert.That(prey.IsDefeated, Is.False);
			Assert.That(Vector2.Distance(prey.transform.position, hunter.transform.position),
				Is.GreaterThan(prey.BodyRadius + hunter.BodyRadius));
			boost.Invoke(movement, new object[] { false });
		}

		private static void StopCaptureActors(Player player, Enemy enemy)
		{
			player.GetComponent<PlayerMovement>().enabled = false;
			player.GetComponent<PlanetGravity>().enabled = false;
			enemy.GetComponent<EnemyMovement>().enabled = false;
			enemy.GetComponent<PlanetGravity>().enabled = false;
			Vector2 point = new(-40f, -40f);
			foreach (FoodRecord food in AllFood().Where(food => (food.Position - point).sqrMagnitude < 144f))
			{
				food.Position = new Vector2(-100f, 110f);
			}

			PlaceCaptureActor(player, point);
			PlaceCaptureActor(enemy, point + Vector2.right * 6f);
		}

		private static void PlaceCaptureActor(PlanetBody actor, Vector2 position)
		{
			Rigidbody2D body = actor.GetComponent<Rigidbody2D>();
			body.linearVelocity = Vector2.zero;
			body.position = position;
			actor.transform.position = position;
			Physics2D.SyncTransforms();
		}

		[UnityTest, SharedWorld, Timeout(45000)]
		public IEnumerator Bots_MediumAndHardPullFoodThroughTheMagnetAndEasyDoesNot()
		{
			yield return StartSharedMoonGame();
			ISettingsService settings = Resolve<ISettingsService>();
			int previous = settings.Get(GameSettingKeys.BotDifficulty);

			try
			{
				Player player = PrepareMoonPlayer();
				player.transform.position = new Vector2(80f, 80f);
				Enemy bot = Object.FindObjectsByType<Enemy>(FindObjectsInactive.Exclude).First();
				bot.GetComponent<EnemyMovement>().enabled = false;
				bot.GetComponent<PlanetGravity>().enabled = false;
				bot.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero;
				bot.Capacity = 1f;
				bot.transform.position = new Vector2(-40f, -40f);
				Physics2D.SyncTransforms();
				yield return new WaitForSeconds(0.8f);

				foreach (int difficulty in new[] { 0, 1, 2 })
				{
					settings.Set(GameSettingKeys.BotDifficulty, difficulty);
					float reach = FoodMagnetRules.Reach(bot.BodyRadius, FoodMagnetRules.BaseReach, 1f);
					float distance = bot.BodyRadius + (reach - bot.BodyRadius) * 0.6f;
					FoodRecord food = AllFood().First(candidate => candidate.Active && !candidate.IsDropped);
					food.ResetClaim();
					food.Capacity = 0.05f;
					food.SetNutrition(0.02f);
					food.Position = (Vector2)bot.transform.position + Vector2.right * distance;
					float before = bot.Capacity;

					yield return new WaitForSeconds(0.6f);

					bool fed = bot.Capacity > before + 0.01f;
					Assert.That(fed, Is.EqualTo(difficulty != 0), "Difficulty " + difficulty);
				}
			}
			finally
			{
				settings.Set(GameSettingKeys.BotDifficulty, previous);
			}
		}
	}
}
