#region Copyright & License Information
/*
 * Part of the OpenSYW "Seven Years War" mod.
 */
#endregion

using System.Collections.Generic;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Mods.Common.Orders;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Syw.Traits;
using OpenRA.Orders;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Syw.Orders
{
	// Targeting mode entered by the BuilderPalette chrome logic after the player clicks a "Build X" button. Shows the
	// building see-through under the cursor (its ActorPreviewPlaceBuildingPreview, centred on the cursor as the engine's
	// placement does), with its footprint red where it can't go, and sends the chosen worker to build there on a
	// confirming click (see Builder.cs); the other button cancels. Unlike the engine's PlaceBuildingOrderGenerator, the
	// order goes to that worker, not to a player-wide production queue. A building without a preview shows its
	// footprint's outline instead (white or red). The preview follows OpenPW's port of this class.
	public class BuildAtCellOrderGenerator : IOrderGenerator
	{
		readonly string worldDefaultCursor = ChromeMetrics.Get<string>("WorldDefaultCursor");
		readonly Actor builderActor;
		readonly string actorType;
		readonly ActorInfo actorInfo;
		readonly BuildingInfo buildingInfo;
		readonly IPlaceBuildingPreviewGeneratorInfo previewInfo;

		// Made on the first frame drawn, as it needs the world renderer.
		WorldRenderer worldRenderer;
		IPlaceBuildingPreview preview;

		public BuildAtCellOrderGenerator(World world, Actor builderActor, string actorType)
		{
			this.builderActor = builderActor;
			this.actorType = actorType;
			actorInfo = world.Map.Rules.Actors[actorType];
			buildingInfo = actorInfo.TraitInfo<BuildingInfo>();
			previewInfo = actorInfo.TraitInfoOrDefault<IPlaceBuildingPreviewGeneratorInfo>();
		}

		void MakePreview(WorldRenderer wr)
		{
			if (worldRenderer != null)
				return;

			worldRenderer = wr;
			if (previewInfo == null)
				return;

			var owner = builderActor.Owner;
			var init = new TypeDictionary { new FactionInit(owner.Faction.InternalName), new OwnerInit(owner) };
			foreach (var api in actorInfo.TraitInfos<IActorPreviewInitInfo>())
				foreach (var o in api.ActorPreviewInits(actorInfo, ActorPreviewType.PlaceBuilding))
					init.Add(o);

			preview = previewInfo.CreatePreview(wr, actorInfo, init);
		}

		// The building's top-left cell: with a preview, the one that puts the building's centre under the cursor.
		CPos TopLeft(CPos cell)
		{
			if (preview == null)
				return cell;

			var viewport = worldRenderer.Viewport;
			return viewport.ViewToWorld(viewport.WorldToViewPx(viewport.ViewToWorldPx(Viewport.LastMousePos) + preview.TopLeftScreenOffset));
		}

		bool BuilderGone => builderActor.IsDead || builderActor.Disposed || !builderActor.IsInWorld;

		bool CanPlace(World world, CPos topLeft) => CoastalBuilding.CanPlace(world, builderActor, actorInfo, buildingInfo, topLeft);

		// Confirmed and cancelled like the other targeting modes, on the button's release (see SywOrderGenerator).
		MouseButton IOrderGenerator.ActionButton => SywOrderGenerator.ConfirmButton;

		IEnumerable<Order> IOrderGenerator.Order(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			if (mi.Event != MouseInputEvent.Up)
				return [];

			if (mi.Button == SywOrderGenerator.DismissButton)
			{
				world.CancelInputMode();
				return [];
			}

			if (mi.Button != SywOrderGenerator.ConfirmButton)
				return [];

			if (BuilderGone)
			{
				world.CancelInputMode();
				return [];
			}

			var topLeft = TopLeft(cell);
			if (!CanPlace(world, topLeft))
				return [];

			world.CancelInputMode();
			return
			[
				new Order(Builder.OrderID, builderActor, Target.FromCell(world, topLeft), false)
				{
					TargetString = actorType,
					SuppressVisualFeedback = true,
				},
			];
		}

		void IOrderGenerator.Tick(World world)
		{
			if (BuilderGone)
				world.CancelInputMode();
			else
				preview?.Tick();
		}

		void IOrderGenerator.SelectionChanged(World world, IEnumerable<Actor> selected) { }

		// The building see-through; its footprint red over it where it can't be placed. The whole footprint, as
		// placement is checked for the footprint as a whole (CoastalBuilding.CanPlace: a shipyard needs a shore).
		IEnumerable<IRenderable> IOrderGenerator.Render(WorldRenderer wr, World world)
		{
			MakePreview(wr);
			if (BuilderGone || preview == null)
				return [];

			var topLeft = TopLeft(wr.Viewport.ViewToWorld(Viewport.LastMousePos));
			var cellType = CanPlace(world, topLeft) ? PlaceBuildingCellType.Valid : PlaceBuildingCellType.Invalid;
			var footprint = buildingInfo.Tiles(topLeft).ToDictionary(t => t, _ => cellType);
			return preview.Render(wr, topLeft, footprint);
		}

		IEnumerable<IRenderable> IOrderGenerator.RenderAboveShroud(WorldRenderer wr, World world) { yield break; }

		IEnumerable<IRenderable> IOrderGenerator.RenderAnnotations(WorldRenderer wr, World world)
		{
			MakePreview(wr);
			if (BuilderGone)
				yield break;

			var cell = TopLeft(wr.Viewport.ViewToWorld(Viewport.LastMousePos));
			if (preview != null)
			{
				foreach (var r in preview.RenderAnnotations(wr, cell))
					yield return r;

				yield break;
			}

			// No preview: the footprint's outline, white if the building can be placed there, red if not.
			var tiles = buildingInfo.Tiles(cell).ToList();
			if (tiles.Count == 0)
				yield break;

			var color = CanPlace(world, cell) ? Color.White : Color.Red;
			var half = new WVec(512, 512, 0);
			var topLeft = world.Map.CenterOfCell(new CPos(tiles.Min(t => t.X), tiles.Min(t => t.Y))) - half;
			var bottomRight = world.Map.CenterOfCell(new CPos(tiles.Max(t => t.X), tiles.Max(t => t.Y))) + half;
			var corners = new[]
			{
				topLeft, new WPos(bottomRight.X, topLeft.Y, topLeft.Z), bottomRight, new WPos(topLeft.X, bottomRight.Y, topLeft.Z),
			};

			yield return new PolygonAnnotationRenderable(corners, topLeft, 2, color);
		}

		string IOrderGenerator.GetCursor(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			return CanPlace(world, TopLeft(cell)) ? worldDefaultCursor : "move-blocked";
		}

		bool IOrderGenerator.HandleKeyPress(KeyInput e) { return false; }

		void IOrderGenerator.Deactivate() { }
	}
}
