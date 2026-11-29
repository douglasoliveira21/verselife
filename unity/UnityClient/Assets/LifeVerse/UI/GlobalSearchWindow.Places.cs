using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The tab Lugares: the places as a grid of square pictures with the chosen one open beside it (its large picture, what is known of it, going there, favourite, link and report). In a window with no room
    /// for both, choosing a place opens its details in the place of the grid, as on the other tabs.
    /// </summary>
    public sealed partial class GlobalSearchWindow
    {
        private sealed class PlacesView
        {
            public readonly VisualElement Area = new VisualElement { name = "places" }, Pane = new VisualElement { name = "place-pane" }, Under = new VisualElement { name = "places-pages" };
            public readonly ScrollView Grid = new ScrollView { name = "places-grid" };
            public Label Count; public SquarePhoto Big;
            public readonly List<(Button Tile, SquarePhoto Photo)> Tiles = new List<(Button, SquarePhoto)>();
            public int PerRow = 1, Selected = -1; public float Side;
        }

        private PlacesView _places;
        /// <summary>Whether the chosen place is shown beside the grid.</summary>
        public bool PlaceBeside => _places != null && _places.Side > 0f;

        public const float PaneFrom = 220f, PaneMost = 380f, TileLeast = 180f;

        /// <summary>For a room of a size: the tiles in a line, the width of a tile and the side of the picture of the chosen place (0: no room to show it beside the grid).</summary>
        public static (int PerRow, float Tile, float Pane) PlacesLayout(float width, float height)
        {
            var pane = Mathf.Floor(Mathf.Min(PaneMost, Mathf.Min(height - 222f, width - 420f))); if (pane < PaneFrom) pane = 0f;
            var grid = Mathf.Max(100f, width - (pane > 0f ? pane + 12f : 0f) - 14f); var perRow = Mathf.Max(1, Mathf.FloorToInt(grid / TileLeast));
            return (perRow, Mathf.Floor(grid / perRow) - 10f, pane);
        }

        /// <summary>The empty page of the tab, with the room for the bar, the grid, the chosen place and the pages of results.</summary>
        private PlacesView BuildPlaces()
        {
            var view = new PlacesView(); _rows.Clear(); Marked = -1;   // the results of the page before are gone
            view.Area.style.flexDirection = FlexDirection.Row; view.Area.style.flexGrow = 1; view.Area.style.flexShrink = 1; view.Area.style.minHeight = 0; view.Area.style.overflow = Overflow.Hidden; view.Area.style.marginTop = 6;
            view.Grid.style.flexGrow = 1; view.Grid.style.minHeight = 0; view.Grid.AddToClassList("lv-places-grid"); view.Pane.AddToClassList("lv-place-pane"); view.Pane.style.display = DisplayStyle.None;
            view.Area.Add(view.Grid); view.Area.Add(view.Pane); view.Area.RegisterCallback<GeometryChangedEvent>(_ => { if (_places == view) ArrangePlaces(); });
            return view;
        }

        private void DrawPlaces(List<JsonElement> items, Action back)
        {
            var view = _places; _rows.Clear(); Marked = -1; ThumbnailsShown = 0; TrimPictures(); view.Grid.Clear(); view.Tiles.Clear(); view.Selected = -1; view.Pane.Clear(); Opened = Guid.Empty;
            foreach (var item in items)
            {
                var id = G(item, "id"); var it = item; var at = view.Tiles.Count; _shown[id] = (item, back);
                var tile = UiKit.Button("", () => ChoosePlace(at, true), "lv-place-tile"); tile.tooltip = S(item, "title");
                var photo = PlacePhoto(item, 44f); tile.Add(photo);
                if (Flag(item, "favorite")) { var star = new VisualElement { pickingMode = PickingMode.Ignore }; star.AddToClassList("lv-star"); star.Add(new Icon("star", 16f)); photo.Add(star); }
                tile.Add(UiKit.Text(S(it, "title"), "lv-bold", "lv-one-line", "lv-tile-name")); tile.Add(UiKit.Text(Describe(it), "lv-small", "lv-muted", "lv-one-line", "lv-tile-kind"));
                tile.style.width = TileLeast - 10f; photo.SetSide(TileLeast - 24f);
                view.Grid.Add(tile); view.Tiles.Add((tile, photo)); _rows.Add((tile, item, back)); RowIds.Add(id);
            }
            if (items.Count == 0) { var none = UiKit.Text("Nada encontrado. Tente outras palavras ou outra aba.", "lv-small", "lv-muted"); none.style.whiteSpace = WhiteSpace.Normal; view.Grid.Add(none); }
            ArrangePlaces();
        }

        /// <summary>The square picture of a result; without one the picture says so.</summary>
        private SquarePhoto PlacePhoto(JsonElement item, float icon)
        {
            var path = PictureOf(item); var photo = new SquarePhoto(IconOfKind(S(item, "kind")), icon, null, path == null ? "sem foto" : null);
            photo.pickingMode = PickingMode.Ignore; if (path != null) LoadResultPicture(path, texture => { photo.Show(texture); ThumbnailsShown++; });
            return photo;
        }

        private void ArrangePlaces()
        {
            var view = _places; var width = view.Area.layout.width; var height = view.Area.layout.height; if (!float.IsFinite(width) || !float.IsFinite(height) || width < 1f || height < 1f) return;
            var (perRow, tile, pane) = PlacesLayout(width, height); view.PerRow = perRow; view.Side = pane;
            foreach (var (button, photo) in view.Tiles) { button.style.width = tile; photo.SetSide(tile - 14f); }
            view.Pane.style.display = pane > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (pane > 0f) { view.Pane.style.width = pane; view.Big?.SetSide(pane); if (view.Selected < 0 && view.Tiles.Count > 0) ChoosePlace(0, false); }
            else if (view.Selected >= 0) { view.Tiles[view.Selected].Tile.RemoveFromClassList("lv-selected"); view.Selected = -1; view.Pane.Clear(); view.Big = null; Opened = Guid.Empty; }
        }

        /// <summary>Chooses a place of the grid: beside it when there is room, else in the details page. The first one is shown by itself and does not count as opened by the person.</summary>
        private void ChoosePlace(int index, bool byPerson)
        {
            var view = _places; if (view == null || index < 0 || index >= view.Tiles.Count || index >= _rows.Count) return;
            var (_, item, back) = _rows[index]; if (view.Side <= 0f) { if (byPerson) Detail(item, back); return; }
            if (view.Selected >= 0 && view.Selected < view.Tiles.Count) view.Tiles[view.Selected].Tile.RemoveFromClassList("lv-selected");
            view.Selected = index; view.Tiles[index].Tile.AddToClassList("lv-selected"); DrawPane(item, byPerson);
        }

        private void DrawPane(JsonElement item, bool byPerson)
        {
            var view = _places; var kind = S(item, "kind"); var id = G(item, "id"); var title = S(item, "title"); Opened = id; FactsText = ""; Access = ""; Relation = ""; Bought = false;
            if (byPerson) Signal("open");
            view.Pane.Clear(); view.Big = PlacePhoto(item, 54f); view.Big.SetSide(view.Side); view.Pane.Add(view.Big);
            var name = UiKit.Text(title, "lv-pane-name", "lv-one-line"); view.Pane.Add(name);
            var info = new ScrollView { name = "place-info" }; info.style.flexGrow = 1; info.style.flexShrink = 1; info.style.minHeight = 0; view.Pane.Add(info);
            var island = G(item, "islandId"); float? x = Has(item, "x") ? (float)D(item, "x") : (float?)null; float? z = Has(item, "z") ? (float)D(item, "z") : (float?)null; var place = kind == "island" ? id : island;
            var facts = new VisualElement();
            In(info, () =>
            {
                Line(Describe(item), "lv-small", "lv-muted"); info.Add(facts);
                if (S(item, "description").Length > 0) Line(S(item, "description"));
            });
            Button go = null;
            if (place != Guid.Empty) { go = GoButton(kind, title, place, x, z); go.AddToClassList("lv-go"); view.Pane.Add(go); }
            // the report asks for its reason only when someone wants to report
            var report = new VisualElement { name = "place-report" }; report.style.display = DisplayStyle.None;
            var actions = new VisualElement(); actions.AddToClassList("lv-wrap"); actions.style.justifyContent = Justify.Center; view.Pane.Add(actions);
            actions.Add(UiKit.WithIcon(FavoriteButton(item), "star", 15f)); var copy = CopyButton(kind, id, x, z); copy.text = "Copiar link"; actions.Add(UiKit.WithIcon(copy, "link", 15f));
            actions.Add(UiKit.WithIcon(Btn("Denunciar…", () => { var open = report.style.display == DisplayStyle.None; report.style.display = open ? DisplayStyle.Flex : DisplayStyle.None; if (open) info.schedule.Execute(() => info.ScrollTo(report)).ExecuteLater(30); }), "alert", 15f));
            info.Add(report); In(report, () => ReportParts(item));
            if (place != Guid.Empty) PlaceInfo(place, go, facts);
        }
    }
}
