using Il2Cpp;
using LittleWitchNobetaAP.Archipelago;
using Newtonsoft.Json;
using Tomlet;
using UnityEngine;
using UnityEngine.UI;

namespace LittleWitchNobetaAP.Patches;

public static class SaveSlotDetails
{
    private static readonly Dictionary<string, Sprite> Sprites = new();
    private static readonly string[] MagicSprites = { "Item_Arcane", "Item_Ice", "Item_Fire", "Item_Thunder", "Item_Wind", "Item_Absorb", "Item_BagMaxAdd" };
    private static readonly string[] MagicNames = { "ARC", "ICE", "FIRE", "THN", "WIND", "ABS", "BAG" };
    private static readonly string[] BossSprites = { "BR_Boss01", "BR_Boss01", "BR_Boss02", "BR_Boss03", "BR_Boss04", "BR_Boss05" };
    private static readonly string[] BossNames = { "SA", "EA", "TA", "MO", "V", "V2" };
    private static readonly Color Ink = new(.93f, .94f, .88f);
    private static readonly Color Muted = new(.66f, .73f, .69f);
    private static GameBattleSelectPackage? _bossPortraits;

    public static void RefreshSprites()
    {
        if (_bossPortraits == null) _bossPortraits = Resources.Load<GameBattleSelectPackage>("BattleSelectPackage");
        if (_bossPortraits != null)
            foreach (var sprite in _bossPortraits.bossRushSprites)
                if (sprite != null && BossSprites.Contains(sprite.name)) Sprites[sprite.name] = sprite;
        var valuables = Game.GetCanvas<UIValuablesDesc>();
        if (valuables != null)
            foreach (var sprite in valuables.iconSprites)
                if (sprite != null && sprite.name == "Valuable089") Sprites[sprite.name] = sprite;
        foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>())
            if (MagicSprites.Contains(sprite.name) || BossSprites.Contains(sprite.name)
                || sprite.name is "MoneySoul" or "CurseValue" or "Valuable089") Sprites[sprite.name] = sprite;
    }

    public static void Update(UIGameSaveHandler handler, int slot, bool hasFile)
    {
        SaveSlotSummary? summary = null;
        if (hasFile && ArchipelagoSaveFile.IsArchipelagoSave(slot))
        {
            try
            {
                var table = TomlParser.ParseFile(ArchipelagoSaveFile.FilePath(slot)).GetSubTable("LwnApSaveFileCategory");
                summary = new SaveSlotSummary { PlayerName = table.ContainsKey("SlotName") ? table.GetString("SlotName") : "" };
                if (table.ContainsKey("Summary") && !string.IsNullOrEmpty(table.GetString("Summary")))
                {
                    var storedSummary = JsonConvert.DeserializeObject<SaveSlotSummary>(table.GetString("Summary"));
                    if (storedSummary?.IsValid == true) summary = storedSummary;
                }
            }
            catch (Exception)
            {
                summary = new SaveSlotSummary();
            }
        }
        
        var existingSummary = handler.transform.Find("ArchipelagoSaveDetails");
        handler.location.gameObject.SetActive(hasFile && summary is null);
        handler.difficulty.gameObject.SetActive(hasFile && summary is null);
        handler.timeStamp.gameObject.SetActive(hasFile && summary is null);
        if (summary is null)
        {
            if (existingSummary != null) existingSummary.gameObject.SetActive(false);
            return;
        }
        
        var root = existingSummary != null ? existingSummary.GetComponent<RectTransform>()
            : new GameObject("ArchipelagoSaveDetails").AddComponent<RectTransform>();
        root.SetParent(handler.transform, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        root.gameObject.SetActive(true);
        var width = root.rect.width;
        var panelWidth = Mathf.Min(420, width * .46f);
        var panelLeft = width - panelWidth - 16;
        var textLeft = root.InverseTransformPoint(handler.image.rectTransform.TransformPoint(
            new Vector3(handler.image.rectTransform.rect.xMax, 0, 0))).x - root.rect.xMin + 22;
        var textWidth = Mathf.Max(80, panelLeft - textLeft - 16);

        CreateLabel(root, handler.location, "Area", handler.location.text, textLeft, 12, textWidth, 50, 21);
        CreateLabel(root, handler.timeStamp, "Player", "Player: " + (string.IsNullOrEmpty(summary.PlayerName) ? "—" : summary.PlayerName), textLeft, 65, textWidth, 22, 16);
        CreateLabel(root, handler.difficulty, "Difficulty", handler.difficulty.text, textLeft, 91, textWidth, 20, 15);
        CreateLabel(root, handler.timeStamp, "Date", handler.timeStamp.text, textLeft, 116, textWidth, 20, 14);

        CreateLabel(root, handler.timeStamp, "ArchipelagoSaveMarker", "AP", width - 48, 10, 32, 28, 20,
            TextAnchor.MiddleCenter);
        CreateLabel(root, handler.timeStamp, "Locations",
            summary.HasProgress ? $"{summary.CollectedLocationCount}/{summary.TotalLocationCount} collected" : "—/— collected",
            width - 202, 12, 146, 24, 16, TextAnchor.MiddleRight);
        CreateLabel(root, handler.timeStamp, "Goal", "Goal: " + (summary.HasProgress ? summary.Goal : "—"), panelLeft, 12, panelWidth - 190, 24, 15);

        for (var i = 0; i < 7; i++)
        {
            var x = panelLeft + i * panelWidth / 7;
            CreateIcon(root, "MagicIcon" + i, GetSprite(MagicSprites[i]), x, 42, 25, true,
                !summary.HasProgress || (i == 6 ? summary.BagSize : summary.MagicLevels[i]) > 0);
            CreateLabel(root, handler.timeStamp, "MagicLevel" + i,
                summary.HasProgress ? (i == 6 ? summary.BagSize : summary.MagicLevels[i]).ToString() : "—",
                x + 28, 42, 26, 25, 17);
            CreateLabel(root, handler.timeStamp, "MagicName" + i, MagicNames[i], x, 65, 50, 14, 11);
        }

        var showBosses = summary.HasProgress && (summary.ShowSouls || summary.ShowTokens);
        for (var i = 0; i < 6; i++)
        {
            var x = panelLeft + i * panelWidth / 6 + 12;
            CreateIcon(root, "Boss" + i, GetSprite(BossSprites[i]), x, 81, 28, showBosses,
                (summary.ShowSouls && summary.Souls[i]) || (summary.ShowTokens && summary.Tokens[i]));
            CreateLabel(root, handler.timeStamp, "BossName" + i, BossNames[i], x - 5, 107, 38, 14, 11,
                TextAnchor.MiddleCenter).gameObject.SetActive(showBosses);
            CreateIcon(root, "BossSoul" + i, GetSprite("MoneySoul"), summary.ShowTokens ? x - 1 : x + 7,
                121, 14, showBosses && summary.ShowSouls, summary.Souls[i]);
            CreateIcon(root, "BossToken" + i, GetSprite("CurseValue"), summary.ShowSouls ? x + 17 : x + 7,
                121, 14, showBosses && summary.ShowTokens, summary.Tokens[i]);
        }
        
        var showKeys = summary is { HasProgress: true, ShowKeys: true };
        var keyY = showBosses ? 138 : 87;
        CreateLabel(root, handler.timeStamp, "Keys", "Trial keys", panelLeft, keyY, 62, 16, 11)
            .gameObject.SetActive(showKeys);
        for (var i = 0; i < 3; i++)
        {
            CreateIcon(root, "Key" + i, GetSprite("Valuable089"), panelLeft + 67 + i * (panelWidth - 67) / 3,
                keyY, 15, showKeys, summary.Keys[i]);
            var label = CreateLabel(root, handler.timeStamp, "KeyName" + i, SaveSlotSummary.TrialAreas[i],
                panelLeft + 67 + i * (panelWidth - 67) / 3 + 18, keyY, (panelWidth - 67) / 3 - 19, 16, 11);
            label.color = summary.Keys[i] ? Ink : Muted;
            label.gameObject.SetActive(showKeys);
        }
    }

    private static Sprite? GetSprite(string name) => Sprites.TryGetValue(name, out var sprite) ? sprite : null;

    private static void PlaceRect(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y - 10);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static Text CreateLabel(RectTransform root, Text template, string name, string text, float x, float y,
        float width, float height, int fontSize, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        var existing = root.Find(name);
        var label = existing != null ? existing.GetComponent<Text>() : new GameObject(name).AddComponent<Text>();
        label.transform.SetParent(root, false);
        label.font = template.font;
        label.fontStyle = FontStyle.Normal;
        label.fontSize = fontSize;
        label.color = Ink;
        label.text = text;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.supportRichText = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        PlaceRect(label.rectTransform, x, y, width, height);
        return label;
    }

    private static void CreateIcon(RectTransform root, string name, Sprite? sprite, float x, float y, float size, bool show, bool received)
    {
        var existing = root.Find(name);
        var image = existing != null ? existing.GetComponent<Image>() : new GameObject(name).AddComponent<Image>();
        image.transform.SetParent(root, false);
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.color = new Color(1, 1, 1, received ? 1 : .35f);
        PlaceRect(image.rectTransform, x, y, size, size);
        image.gameObject.SetActive(show && sprite != null);
    }
}
