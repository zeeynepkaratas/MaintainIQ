using System.ComponentModel;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Tile;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Services.Maintenance;

namespace MaintainIQ.UI;

internal sealed class EquipmentCards : GridControl
{
    private readonly TileView _tiles;
    private EquipmentCard[] _cards=[];
    private int _version;
    public EquipmentCards(Action<int> selectEquipment)
    {
        Dock=DockStyle.Fill;
        _tiles=new TileView(this);
        MainView=_tiles;
        _tiles.OptionsTiles.ItemSize=new Size(300,244);
        _tiles.OptionsTiles.Orientation=Orientation.Vertical;
        _tiles.OptionsTiles.ColumnCount=3;
        _tiles.Appearance.ItemNormal.BackColor=Color.White;
        _tiles.Appearance.ItemNormal.BorderColor=UiColors.Line;
        _tiles.Appearance.ItemHovered.BackColor=UiColors.TealSoft;
        _tiles.Appearance.ItemSelected.BackColor=UiColors.TealSoft;
        TileViewItemElement Text(string field,TileItemContentAlignment alignment,Point location,Font font,Color color,int width,int lines=1)
        {
            var element=new TileViewItemElement { Column=_tiles.Columns.AddVisible(field), TextAlignment=alignment, TextLocation=location, MaxLineCount=lines, MaxWidth=width };
            element.Appearance.Normal.Font=font;
            element.Appearance.Normal.ForeColor=color;
            _tiles.TileTemplate.Add(element);
            return element;
        }
        // Görsel sağ üstte durur; kod ve ad onunla çakışmayacak genişlikte tutulur.
        Text(nameof(EquipmentCard.Code),TileItemContentAlignment.TopLeft,new Point(16,14),new Font("Segoe UI",9,FontStyle.Bold),UiColors.Teal,145);
        Text(nameof(EquipmentCard.Name),TileItemContentAlignment.TopLeft,new Point(16,40),new Font("Segoe UI",13,FontStyle.Bold),UiColors.Ink,145,3);
        Text(nameof(EquipmentCard.Location),TileItemContentAlignment.BottomLeft,new Point(16,-66),new Font("Segoe UI",9),UiColors.Muted,260);
        Text(nameof(EquipmentCard.Maintenance),TileItemContentAlignment.BottomLeft,new Point(16,-40),new Font("Segoe UI",9),UiColors.Ink,260);
        Text(nameof(EquipmentCard.State),TileItemContentAlignment.BottomLeft,new Point(16,-14),new Font("Segoe UI",10,FontStyle.Bold),UiColors.Teal,260);
        var photo=new TileViewItemElement { Column=_tiles.Columns.AddVisible(nameof(EquipmentCard.Photo)), Text="" };
        photo.ImageOptions.ImageAlignment=TileItemContentAlignment.TopRight;
        photo.ImageOptions.ImageLocation=new Point(-12,12);
        photo.ImageOptions.ImageSize=new Size(88,88);
        photo.ImageOptions.ImageScaleMode=TileItemImageScaleMode.ZoomInside;
        _tiles.TileTemplate.Add(photo);
        _tiles.ItemCustomize+=(_,e)=>
        {
            if(_tiles.GetRow(e.RowHandle) is not EquipmentCard card) return;
            if(card.IsMaintenanceDue && e.Item.Elements.FirstOrDefault(x=>x.Text==card.Maintenance) is { } due) due.Appearance.Normal.ForeColor=UiColors.Amber;
            if(card.IsFaulty && e.Item.Elements.FirstOrDefault(x=>x.Text==card.State) is { } state) state.Appearance.Normal.ForeColor=UiColors.Red;
        };
        _tiles.ItemClick+=(_,_)=> { if (_tiles.GetFocusedRow() is EquipmentCard row) selectEquipment(row.Id); };
    }

    public void SetItems(IReadOnlyList<EquipmentTreeItemDto> rows,IReadOnlyDictionary<int,NextMaintenance> maintenance)
    {
        _version++;
        var previous=_cards;
        _cards=rows.Select(x=>new EquipmentCard(x,maintenance.GetValueOrDefault(x.Id))).ToArray();
        DataSource=_cards;
        foreach(var card in previous) card.Photo?.Dispose();
    }

    /// <summary>Fotoğrafları sırayla yükler. Liste yenilenirse veya form kapanırsa eski yükleme sonuçsuz bırakılır.</summary>
    public async Task LoadPhotosAsync(Func<int,Task<Image?>> load)
    {
        var version=++_version;
        for(var index=0;index<_cards.Length;index++)
        {
            var card=_cards[index];
            var image=await load(card.Id);
            if(IsDisposed || version!=_version) { image?.Dispose(); return; }
            var previous=card.Photo;
            card.Photo=image;
            _tiles.RefreshRow(_tiles.GetRowHandle(index));
            previous?.Dispose();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing) _version++;
        base.Dispose(disposing);
        if(disposing) foreach(var card in _cards) card.Photo?.Dispose();
    }
}

internal sealed class EquipmentCard(EquipmentTreeItemDto item,NextMaintenance? next)
{
    [Browsable(false)] public int Id=>item.Id;
    public string Code=>item.Code;
    public string Name=>item.Name;
    public string Location=>item.Location;
    public string State=>UiLabels.Equipment(item.Status);
    public string Maintenance=>UiLabels.Maintenance(next);
    [Browsable(false)] public bool IsMaintenanceDue=>next?.IsDue==true;
    [Browsable(false)] public bool IsFaulty=>item.Status==MaintainIQ.Domain.Enums.EquipmentStatus.Faulty;
    public Image? Photo {get;set;}
}
