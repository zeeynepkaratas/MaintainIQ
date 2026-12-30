using DevExpress.XtraEditors;
using MaintainIQ.Data.ReadModels;

namespace MaintainIQ.UI;

internal sealed class FailurePhotosDialog : XtraForm
{
    private readonly FailurePresenter _presenter;
    private readonly FailureListItemDto _failure;
    private readonly FlowLayoutPanel _gallery=new() { Dock=DockStyle.Fill, AutoScroll=true, Padding=new Padding(20), BackColor=UiColors.Canvas };
    private readonly Label _status=new() { Dock=DockStyle.Bottom, Height=32, Padding=new Padding(20,4,0,0), ForeColor=UiColors.Muted };
    private readonly SimpleButton _upload=new() { Text="Fotoğraf ekle", Width=150, Margin=new Padding(20,8,0,0) };

    public FailurePhotosDialog(FailurePresenter presenter,FailureListItemDto failure)
    {
        _presenter=presenter; _failure=failure;
        Text="Arıza fotoğrafları";
        StartPosition=FormStartPosition.CenterParent;
        ClientSize=new Size(800,560); MinimumSize=new Size(600,450);
        Font=new Font("Segoe UI",10);
        Controls.Add(_gallery);
        var toolbar=new FlowLayoutPanel {Dock=DockStyle.Top,Height=58,BackColor=Color.White};
        UiDesign.Button(_upload,true);
        _upload.Visible=presenter.CanReport;
        toolbar.Controls.Add(_upload);
        Controls.Add(toolbar);
        Controls.Add(new PageHeading {Title="Arıza fotoğrafları",Subtitle=$"{failure.EquipmentName} • {UiLabels.Severity(failure.Severity)} • {UiLabels.Failure(failure.Status)}"});
        Controls.Add(_status);
        _gallery.BringToFront();
        Shown+=async (_,_)=>await LoadAsync();
        _upload.Click+=async (_,_)=>
        {
            using var dialog=new OpenFileDialog {Filter="Fotoğraflar|*.jpg;*.jpeg;*.png",Multiselect=false};
            if (dialog.ShowDialog(this)!=DialogResult.OK) return;
            _upload.Enabled=false;
            try { await presenter.UploadPhotoAsync(failure.Id,dialog.FileName); await LoadAsync(); }
            catch(Exception exception) { if(!IsDisposed) UiErrors.Show(exception); }
            finally { if(!IsDisposed) _upload.Enabled=true; }
        };
    }

    private async Task LoadAsync()
    {
        _upload.Enabled=false;
        try
        {
            var photos=await _presenter.PhotosAsync(_failure.Id);
            if(IsDisposed) return;
            ClearGallery();
            if(photos.Count==0) _gallery.Controls.Add(new Label {Text="Henüz fotoğraf eklenmedi.\nArızanın genel ve yakın plan görüntülerini ekleyebilirsiniz.",AutoSize=true,Padding=new Padding(10),ForeColor=UiColors.Muted});
            foreach(var photo in photos)
            {
                var image=await _presenter.PhotoAsync(photo.Id,false);
                if(IsDisposed) {image.Dispose();return;}
                var card=new Panel {Width=190,Height=190,Margin=new Padding(8),BackColor=Color.White};
                var picture=new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=image,Cursor=Cursors.Hand,Padding=new Padding(8)};
                var label=new Label {Text=photo.OriginalFileName,Dock=DockStyle.Bottom,Height=36,Padding=new Padding(8),AutoEllipsis=true,ForeColor=UiColors.Ink};
                picture.Click+=async (_,_)=>
                {
                    try
                    {
                        using var original=await _presenter.PhotoAsync(photo.Id,true);
                        if(IsDisposed) {original.Dispose();return;}
                        using var preview=new XtraForm {Text=photo.OriginalFileName,ClientSize=new Size(900,650),StartPosition=FormStartPosition.CenterParent};
                        using var box=new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=original,BackColor=UiColors.Navy};
                        preview.Controls.Add(box);
                        preview.ShowDialog(this);
                    }
                    catch(Exception exception) {if(!IsDisposed) UiErrors.Show(exception);}
                };
                card.Controls.Add(picture); card.Controls.Add(label); picture.BringToFront();
                _gallery.Controls.Add(card);
            }
            _status.Text=$"{photos.Count} fotoğraf • JPG / PNG • En fazla 5 MB • Büyütmek için görsele tıklayın";
        }
        catch(Exception exception) {if(!IsDisposed) UiErrors.Show(exception);}
        finally {if(!IsDisposed) _upload.Enabled=true;}
    }
    private void ClearGallery()
    {
        foreach(var control in _gallery.Controls.Cast<Control>().ToArray())
        {
            foreach(var image in control.Controls.OfType<PictureBox>()) image.Image?.Dispose();
            control.Dispose();
        }
    }
    protected override void Dispose(bool disposing) {if(disposing) ClearGallery();base.Dispose(disposing);}
}
