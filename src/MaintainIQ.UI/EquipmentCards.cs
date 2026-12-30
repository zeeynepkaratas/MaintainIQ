using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Tile;
using MaintainIQ.Data.ReadModels;

namespace MaintainIQ.UI;

internal sealed class EquipmentCards : GridControl
{
    private readonly TileView _tiles;
    public EquipmentCards(Action<int> selectEquipment)
    {
        Dock=DockStyle.Fill;
        _tiles=new TileView(this);
        MainView=_tiles;
        _tiles.OptionsTiles.ItemSize=new Size(275,190);
        _tiles.OptionsTiles.Orientation=Orientation.Vertical;
        _tiles.OptionsTiles.ColumnCount=3;
        _tiles.Appearance.ItemNormal.BackColor=Color.White;
        _tiles.Appearance.ItemNormal.BorderColor=UiColors.Line;
        _tiles.Appearance.ItemHovered.BackColor=UiColors.TealSoft;
        _tiles.Appearance.ItemSelected.BackColor=UiColors.TealSoft;
        var code=_tiles.Columns.AddVisible("Code");
        var name=_tiles.Columns.AddVisible("Name");
        var location=_tiles.Columns.AddVisible("Location");
        var state=_tiles.Columns.AddVisible("State");
        var codeElement=new TileViewItemElement { Column=code, TextAlignment=TileItemContentAlignment.TopLeft, TextLocation=new Point(16,14) };
        codeElement.Appearance.Normal.Font=new Font("Segoe UI",9,FontStyle.Bold);
        codeElement.Appearance.Normal.ForeColor=UiColors.Teal;
        var nameElement=new TileViewItemElement { Column=name, TextAlignment=TileItemContentAlignment.TopLeft, TextLocation=new Point(16,44), MaxLineCount=2 };
        nameElement.Appearance.Normal.Font=new Font("Segoe UI",14,FontStyle.Bold);
        nameElement.Appearance.Normal.ForeColor=UiColors.Ink;
        var locationElement=new TileViewItemElement { Column=location, TextAlignment=TileItemContentAlignment.BottomLeft, TextLocation=new Point(16,-44), MaxLineCount=1 };
        locationElement.Appearance.Normal.Font=new Font("Segoe UI",9);
        locationElement.Appearance.Normal.ForeColor=UiColors.Muted;
        var stateElement=new TileViewItemElement { Column=state, TextAlignment=TileItemContentAlignment.BottomLeft, TextLocation=new Point(16,-14) };
        stateElement.Appearance.Normal.Font=new Font("Segoe UI",10,FontStyle.Bold);
        stateElement.Appearance.Normal.ForeColor=UiColors.Teal;
        _tiles.TileTemplate.Add(codeElement); _tiles.TileTemplate.Add(nameElement);
        _tiles.TileTemplate.Add(locationElement); _tiles.TileTemplate.Add(stateElement);
        _tiles.ItemClick+=(_,_)=> { if (_tiles.GetFocusedRow() is Card row) selectEquipment(row.Id); };
    }
    public void SetItems(IReadOnlyList<EquipmentTreeItemDto> rows) =>
        DataSource=rows.Select(x=>new Card(x.Id,x.Code,x.Name,x.Location,UiLabels.Equipment(x.Status))).ToArray();
    private sealed record Card(int Id,string Code,string Name,string Location,string State);
}
