using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using System.Drawing;

using RetakesPlugin.Models;
using RetakesPlugin.Utils;
using RetakesPluginShared.Enums;

namespace RetakesPlugin.Services;

public static class SpawnService
{
    private readonly record struct SpawnEntity(uint Index, float SpawnX, float SpawnY, float SpawnZ);

    private static readonly List<SpawnEntity> _spawnEntities = [];

    public static int ShowSpawns(RetakesPlugin plugin, List<Spawn> spawns, Bombsite? bombsite)
    {
        if (bombsite == null)
        {
            return -1;
        }

        ClearAllSpawnModels();

        spawns = [.. spawns.Where(spawn => spawn.Bombsite == bombsite)];

        foreach (var spawn in spawns)
        {
            ShowSpawn(spawn);
        }

        Server.PrintToChatAll($"{plugin.Localizer["retakes.prefix"]} Showing {spawns.Count} spawns for bombsite {bombsite}.");
        Logger.LogInfo("SpawnService", $"Showing {spawns.Count} spawns for bombsite {bombsite}");

        return spawns.Count;
    }

    public static void ShowSpawn(Spawn spawn)
    {
        // Create player model
        var model = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");
        if (model == null || !model.IsValid)
        {
            Logger.LogError("SpawnService", "Failed to create prop_dynamic entity for spawn visualization");
            return;
        }

        try
        {
            // Select model based on team
            string modelPath = spawn.Team == CsTeam.Terrorist ? "agents/models/tm_leet/tm_leet_variantb.vmdl" : "agents/models/ctm_sas/ctm_sas.vmdl";

            var keyValues = new CEntityKeyValues();
            keyValues.SetString("model", modelPath);

            model.UseAnimGraph = false;
            model.DispatchSpawn(keyValues);
            model.AcceptInput("SetAnimation", value: "tools_preview");
            DisablePlayerCollision(model);

            // Set color based on team and planter status
            Color teamColor;
            if (spawn.Team == CsTeam.Terrorist)
            {
                teamColor = spawn.CanBePlanter ? Color.Orange : Color.Red;
            }
            else
            {
                teamColor = Color.Blue;
            }

            // Apply color and glow
            model.Render = Color.FromArgb(200, teamColor.R, teamColor.G, teamColor.B);
            if (model.Glow != null)
            {
                model.Glow.GlowColorOverride = teamColor;
                model.Glow.GlowRange = 2000;
                model.Glow.GlowType = 3;
                model.Glow.GlowRangeMin = 25;
            }

            // Position the model
            model.Teleport(spawn.Vector, spawn.QAngle, new Vector(0, 0, 0));
            TrackEntity(model.Index, spawn);

            CreateSpawnLabel(spawn);

            Logger.LogDebug("SpawnService", $"Created spawn model for {spawn.Team} at {spawn.Vector}");
        }
        catch (Exception ex)
        {
            Logger.LogError("SpawnService", $"Error creating spawn model: {ex.Message}");
            if (model.IsValid) model.Remove();
        }
    }

    private static void DisablePlayerCollision(CDynamicProp model)
    {
        model.Collision.CollisionGroup = (byte)CollisionGroup.COLLISION_GROUP_DEBRIS;
        model.Collision.CollisionAttribute.CollisionGroup = (byte)CollisionGroup.COLLISION_GROUP_DEBRIS;

        Utilities.SetStateChanged(model, "CCollisionProperty", "m_CollisionGroup");
        Utilities.SetStateChanged(model, "CCollisionProperty", "m_collisionAttribute");
    }

    private static void CreateSpawnLabel(Spawn spawn)
    {
        try
        {
            var spawnText = Utilities.CreateEntityByName<CPointWorldText>("point_worldtext");
            if (spawnText == null) return;

            var teamName = spawn.Team == CsTeam.Terrorist ? "T" : "CT";
            var planterText = spawn.CanBePlanter ? " [PLANTER]" : "";
            var bombsiteText = spawn.Bombsite == Bombsite.A ? "A" : "B";

            spawnText.MessageText = $"{teamName}{planterText}\nBombsite {bombsiteText}\n{spawn.Vector.X:F1} {spawn.Vector.Y:F1} {spawn.Vector.Z:F1}";
            spawnText.Enabled = true;
            spawnText.FontSize = 25f;

            Color textColor;
            if (spawn.Team == CsTeam.Terrorist)
            {
                textColor = spawn.CanBePlanter ? Color.Orange : Color.Red;
            }
            else
            {
                textColor = Color.Blue;
            }

            spawnText.Color = textColor;
            spawnText.Fullbright = true;
            spawnText.WorldUnitsPerPx = 0.1f;
            spawnText.DepthOffset = 0.0f;
            spawnText.JustifyHorizontal = PointWorldTextJustifyHorizontal_t.POINT_WORLD_TEXT_JUSTIFY_HORIZONTAL_CENTER;
            spawnText.JustifyVertical = PointWorldTextJustifyVertical_t.POINT_WORLD_TEXT_JUSTIFY_VERTICAL_CENTER;
            spawnText.ReorientMode = PointWorldTextReorientMode_t.POINT_WORLD_TEXT_REORIENT_NONE;

            var textPos = new Vector(spawn.Vector.X, spawn.Vector.Y, spawn.Vector.Z + 80f);
            var textAngle = new QAngle(spawn.QAngle.X, spawn.QAngle.Y + 90f, spawn.QAngle.Z + 90f);

            spawnText.Teleport(textPos, textAngle);
            spawnText.DispatchSpawn();

            TrackEntity(spawnText.Index, spawn);
        }
        catch (Exception ex)
        {
            Logger.LogError("SpawnService", $"Error creating spawn label: {ex.Message}");
        }
    }

    private static void TrackEntity(uint index, Spawn spawn)
    {
        if (index == 0) return;

        _spawnEntities.Add(new SpawnEntity(index, spawn.Vector.X, spawn.Vector.Y, spawn.Vector.Z));
    }

    public static void RemoveSpawnBeam(Spawn spawn)
    {
        try
        {
            var toRemove = _spawnEntities.Where(spawnEntity => BelongsToSpawn(spawnEntity, spawn.Vector)).ToList();
            var removedCount = 0;

            foreach (var spawnEntity in toRemove)
            {
                var entity = Utilities.GetEntityFromIndex<CBaseEntity>((int)spawnEntity.Index);
                if (entity != null && entity.IsValid)
                {
                    entity.Remove();
                    removedCount++;
                }

                _spawnEntities.Remove(spawnEntity);
            }

            if (removedCount > 0)
            {
                Logger.LogDebug("SpawnService", $"Removed {removedCount} spawn visualization entities");
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("SpawnService", $"Error removing spawn visualization: {ex.Message}");
        }
    }

    private static bool BelongsToSpawn(SpawnEntity spawnEntity, Vector spawnPosition)
    {
        var deltaX = spawnEntity.SpawnX - spawnPosition.X;
        var deltaY = spawnEntity.SpawnY - spawnPosition.Y;
        var deltaZ = spawnEntity.SpawnZ - spawnPosition.Z;

        return deltaX * deltaX + deltaY * deltaY + deltaZ * deltaZ < 1.0f;
    }

    public static void ClearAllSpawnModels()
    {
        try
        {
            int clearedCount = 0;
            for (int i = _spawnEntities.Count - 1; i >= 0; i--)
            {
                var entity = Utilities.GetEntityFromIndex<CBaseEntity>((int)_spawnEntities[i].Index);
                if (entity != null && entity.IsValid)
                {
                    entity.Remove();
                    clearedCount++;
                }
            }

            if (clearedCount > 0)
            {
                Logger.LogInfo("SpawnService", $"Cleared {clearedCount} spawn visualization models");
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("SpawnService", $"Error clearing spawn models: {ex.Message}");
        }
        finally
        {
            ClearIndexes();
        }
    }

    public static void Reset() => ClearIndexes();
    private static void ClearIndexes() => _spawnEntities.Clear();
}
