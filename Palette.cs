using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Navigator
{
    protected override CreateParams CreateParams {get{var cp=base.CreateParams;cp.ClassStyle|=0x20000;return cp;}}
    static readonly Color Ink=Color.FromArgb(40,57,71), Muted=Color.FromArgb(98,117,132),
        Blue=Color.FromArgb(18,109,156), Tint=Color.FromArgb(222,242,252), Edge=Color.FromArgb(215,226,234);
    static GraphicsPath Round(Rectangle r,int radius){
        var p=new GraphicsPath();int d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
        p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void Surface(Graphics g,Rectangle r,int radius){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Round(r,radius))
        using(var fill=new LinearGradientBrush(r,Color.White,Color.FromArgb(246,250,253),70))
        using(var pen=new Pen(Edge)){g.FillPath(fill,path);g.DrawPath(pen,path);}
    }
    class Card:Panel{
        readonly int radius;
        public Card(int r){radius=r;DoubleBuffered=true;BackColor=Color.White;}
        protected override void OnPaint(PaintEventArgs e){Surface(e.Graphics,new Rectangle(0,0,Width-1,Height-1),radius);base.OnPaint(e);}
    }
    class Glyph:Button{
        public readonly string Symbol;bool hot,down,active;
        public bool Active{set{active=value;Invalidate();}}
        public Glyph(string symbol){Symbol=symbol;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;TabStop=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Color.FromArgb(251,253,254));
            if(Enabled && (active||hot||down||Focused && ShowFocusCues)){
                using(var b=new SolidBrush(active||down?Tint:Color.FromArgb(235,244,248)))
                using(var path=Round(new Rectangle(1,1,Width-2,Height-2),Math.Min(15,Height/2)))g.FillPath(b,path);
            }
            var color=!Enabled?Color.FromArgb(191,202,211):active||down?Blue:Ink;
            if(Symbol=="tab"){TextRenderer.DrawText(g,Text,Font,ClientRectangle,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
            g.TranslateTransform(Width/2f-10,Height/2f-10);
            using(var p=new Pen(color,1.7f)){
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                switch(Symbol){
                    case "up":case "down":
                        if(Symbol=="down"){g.TranslateTransform(20,20);g.RotateTransform(180);}
                        g.DrawLines(p,new[]{new Point(4,11),new Point(10,5),new Point(16,11)});g.DrawLine(p,10,6,10,16);break;
                    case "list":for(int y=5;y<=15;y+=5){g.DrawLine(p,7,y,16,y);g.DrawLine(p,3,y,3.2f,y);}break;
                    case "saved":g.DrawPolygon(p,new[]{new Point(5,3),new Point(15,3),new Point(15,17),new Point(10,13),new Point(5,17)});break;
                    case "refresh":g.DrawArc(p,3,4,13,13,30,285);g.DrawLines(p,new[]{new Point(16,3),new Point(16,8),new Point(11,8)});break;
                    case "read":g.DrawLine(p,10,2,10,12);g.DrawLines(p,new[]{new Point(6,8),new Point(10,12),new Point(14,8)});g.DrawLines(p,new[]{new Point(3,12),new Point(3,16),new Point(17,16),new Point(17,12)});break;
                    case "close":g.DrawLine(p,5,5,15,15);g.DrawLine(p,15,5,5,15);break;
                }
            }
        }
    }
    sealed class Preview:Form{
        public readonly RichTextBox Body=new RichTextBox();
        public readonly ScrollViewport View;int textHeight;
        public Preview(){
            ShowInTaskbar=false;TopMost=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            BackColor=Color.White;Padding=new Padding(13);Body.Dock=DockStyle.Fill;Body.ReadOnly=true;Body.BorderStyle=BorderStyle.None;
            Body.BackColor=Color.White;Body.ForeColor=Ink;Body.Font=new Font("Microsoft YaHei UI",9);
            Body.DetectUrls=false;Body.ScrollBars=RichTextBoxScrollBars.ForcedVertical;Body.Dock=DockStyle.None;
            View=new ScrollViewport(Body,()=>Metrics(Body).pos,()=>PreviewLimit(),y=>{
                var point=new Point(0,y);SendPoint(Body.Handle,0x04DE,IntPtr.Zero,ref point);
            });Body.ContentsResized+=delegate(object sender,ContentsResizedEventArgs e){textHeight=e.NewRectangle.Height;View.Sync();};View.Dock=DockStyle.Fill;Controls.Add(View);Body.VScroll+=delegate{View.Sync();};
        }
        int PreviewLimit(){if(Body.TextLength==0 || (textHeight>0 && textHeight<=Body.ClientSize.Height))return 0;return Limit(Body);}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override void OnPaint(PaintEventArgs e){Surface(e.Graphics,new Rectangle(0,0,Width-1,Height-1),12);}
    }
    sealed class Row{
        public int Index;public string Prompt;
        public override string ToString(){return (Index+1)+". "+Prompt;}
    }
    readonly Card rail=new Card(25),panel=new Card(18),searchBox=new Card(10);
    readonly Glyph prev=new Glyph("up"),openList=new Glyph("list"),openSaved=new Glyph("saved"),next=new Glyph("down"),
        clearSearch=new Glyph("close"),scan=new Glyph("tab"),closePanel=new Glyph("close"),allTab=new Glyph("tab"),favTab=new Glyph("tab");
    readonly TextBox search=new TextBox();
    readonly ListBox rows=new ListBox();
    ScrollViewport listView;
    readonly ContextMenuStrip copyMenu=new ContextMenuStrip();
    Row copyTarget;
    readonly Label empty=new Label(),placeholder=new Label();
    readonly Preview bubble=new Preview();
    readonly ToolTip tips=new ToolTip();
    readonly System.Windows.Forms.Timer hoverClock=new System.Windows.Forms.Timer();
    bool savedTab,dragging,tracking;
    Point offset,dragStart,startOffset;
    int hovered=-1,shown=-1;
    long hoverSince;
    static int Clamp(int x,int lo,int hi){return Math.Max(lo,Math.Min(hi,x));}
    void Hint(Control c,string value){tips.SetToolTip(c,value);c.AccessibleName=value;}
    void WireDrag(Control c){
        c.MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;tracking=true;dragging=false;dragStart=Cursor.Position;startOffset=offset;c.Capture=true;};
        c.MouseMove+=delegate{
            if(!tracking || Control.MouseButtons!=MouseButtons.Left)return;
            var pos=Cursor.Position;int dx=pos.X-dragStart.X,dy=pos.Y-dragStart.Y;
            if(!dragging && Math.Abs(dx)+Math.Abs(dy)<6)return;
            dragging=true;offset=new Point(startOffset.X+dx,startOffset.Y+dy);HideBubble();PlacePalette();
        };
        c.MouseUp+=delegate{tracking=false;c.Capture=false;BeginInvoke((Action)(()=>dragging=false));};
    }
    void BuildPalette(){
        Text="指令导航 0.10";Font=new Font("Microsoft YaHei UI",9);AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=false;StartPosition=FormStartPosition.Manual;
        BackColor=Color.White;Controls.AddRange(new Control[]{panel,rail});panel.Visible=false;
        int y=11;
        foreach(var g in new[]{prev,openList,openSaved,next}){rail.Controls.Add(g);g.SetBounds(7,y,38,36);y+=41;WireDrag(g);}
        WireDrag(rail);
        Hint(prev,"向前翻");Hint(next,"向后翻");Hint(openList,"展开指令目录");Hint(openSaved,"展开收藏");
        prev.Click+=async delegate{if(!dragging)await Flip(-1);};next.Click+=async delegate{if(!dragging)await Flip(1);};
        openList.Click+=delegate{if(!dragging)SetPanel(true,false);};openSaved.Click+=delegate{if(!dragging)SetPanel(true,true);};
        using(var stream=typeof(Navigator).Assembly.GetManifestResourceStream("Navigator.ico"))
        using(var source=new Icon(stream,new Size(32,32)))Icon=(Icon)source.Clone();
        var logo=new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.White};
        logo.SetBounds(12,13,24,24);logo.Disposed+=delegate{logo.Image.Dispose();};
        var title=new Label{Text="指令导航",Font=new Font(Font.FontFamily,12,FontStyle.Bold),ForeColor=Ink,BackColor=Color.White};
        rows.ScrollAlwaysVisible=true;listView=new ScrollViewport(rows,()=>rows.TopIndex,()=>rows.Items.Count*rows.ItemHeight<=rows.ClientSize.Height?0:Limit(rows),i=>{if(rows.Items.Count>0)rows.TopIndex=Math.Min(i,rows.Items.Count-1);});
        panel.Controls.AddRange(new Control[]{logo,title,scan,closePanel,searchBox,allTab,favTab,listView,empty,status});
        title.SetBounds(42,13,96,29);
        scan.Text="刷新目录";scan.Active=true;Hint(scan,"滚动读取较早和较新的指令，结束后尝试返回原位置");Hint(closePanel,"关闭面板");
        scan.Click+=async delegate{HideBubble();if(GetForegroundWindow()==Handle)SetForegroundWindow(host);await LoadPage(true);};
        closePanel.Click+=delegate{SetPanel(false,savedTab);};
        searchBox.Controls.Add(search);searchBox.Controls.Add(clearSearch);clearSearch.Visible=false;Hint(clearSearch,"清除搜索");clearSearch.Click+=delegate{search.Clear();Activate();search.Focus();};search.BorderStyle=BorderStyle.None;search.ForeColor=Ink;search.AccessibleName="搜索我的指令";
        placeholder.Text="搜索我的指令…";placeholder.ForeColor=Muted;placeholder.BackColor=Color.White;
        searchBox.Controls.Add(placeholder);placeholder.BringToFront();
        placeholder.Click+=delegate{Activate();search.Focus();};
        search.GotFocus+=delegate{placeholder.Hide();};
        search.LostFocus+=delegate{placeholder.Visible=search.TextLength==0;};
        search.MouseDown+=delegate{Activate();search.Focus();};
        search.TextChanged+=delegate{clearSearch.Visible=search.TextLength>0;placeholder.Visible=!search.Focused && search.TextLength==0;Filter(-1);};
        search.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Down && rows.Items.Count>0){rows.Focus();rows.SelectedIndex=0;e.SuppressKeyPress=true;}};
        allTab.Click+=delegate{SetPanel(true,false);};favTab.Click+=delegate{SetPanel(true,true);};
        rows.DrawMode=DrawMode.OwnerDrawFixed;rows.ItemHeight=62;rows.IntegralHeight=false;rows.BorderStyle=BorderStyle.None;
        rows.BackColor=Color.White;rows.AccessibleName="指令列表";rows.DrawItem+=DrawRow;
        rows.MouseMove+=delegate{TrackHover();};rows.MouseWheel+=delegate{HideBubble();};
        rows.MouseDown+=async delegate(object sender,MouseEventArgs e){
            int n=rows.IndexFromPoint(e.Location);if(e.Button!=MouseButtons.Left || n<0)return;
            int i=((Row)rows.Items[n]).Index;HideBubble();
            if(e.X>=rows.ClientSize.Width-36)ToggleStar(i);else await Navigate(i);
        };
        rows.KeyDown+=async delegate(object sender,KeyEventArgs e){
            var row=rows.SelectedItem as Row;if(row==null)return;
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;await Navigate(row.Index);}
            if(e.KeyCode==Keys.Space){e.SuppressKeyPress=true;ToggleStar(row.Index);}
        };
        copyMenu.Renderer=new CopyRenderer();copyMenu.ShowImageMargin=false;copyMenu.ShowCheckMargin=false;
        copyMenu.AutoSize=false;copyMenu.Size=new Size(147,35);copyMenu.Padding=new Padding(5);copyMenu.Font=Font;
        var copy=new ToolStripMenuItem("复制该条指令"){AutoSize=false,Size=new Size(147,31),ForeColor=Ink};
        var icon=new Bitmap(18,18);using(var g=Graphics.FromImage(icon))using(var pen=new Pen(Blue,1.4f)){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.DrawRectangle(pen,3,3,8,10);g.FillRectangle(Brushes.White,6,6,9,10);g.DrawRectangle(pen,6,6,9,10);}
        copy.Image=icon;copy.DisplayStyle=ToolStripItemDisplayStyle.Text;copyMenu.Items.Add(copy);
        copyMenu.SizeChanged+=delegate{if(copyMenu.Width<10 || copyMenu.Height<10)return;using(var path=Round(copyMenu.ClientRectangle,10)){
            var old=copyMenu.Region;copyMenu.Region=new Region(path);if(old!=null)old.Dispose();}};
        copyMenu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){copyTarget=rows.SelectedItem as Row;e.Cancel=copyTarget==null;HideBubble();};
        copy.Click+=delegate{if(copyTarget==null)return;try{Clipboard.SetText(copyTarget.Prompt);status.Text="已复制第 "+(copyTarget.Index+1)+" 条指令。";}
            catch(System.Runtime.InteropServices.ExternalException){status.Text="剪贴板正忙，请再试一次。";}};
        copyMenu.Disposed+=delegate{icon.Dispose();};
        rows.MouseDown+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Right)rows.SelectedIndex=rows.IndexFromPoint(e.Location);};rows.ContextMenuStrip=copyMenu;
        empty.TextAlign=ContentAlignment.MiddleCenter;empty.ForeColor=Muted;empty.BackColor=Color.White;
        status.ForeColor=Muted;status.BackColor=Color.Transparent;status.AutoEllipsis=true;
        status.TextAlign=ContentAlignment.MiddleLeft;status.Padding=new Padding(7,0,0,0);status.Font=new Font(Font.FontFamily,9);status.Text="等待桌面 Work 对话";status.TextChanged+=delegate{tips.SetToolTip(status,status.Text);if(!settingFeedback)ClearFeedback();};
        KeyPreview=true;KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape && expanded){SetPanel(false,savedTab);e.SuppressKeyPress=true;}};
        hoverClock.Interval=90;hoverClock.Tick+=delegate{TrackHover();};hoverClock.Start();
        Filter(-1);Buttons();PlacePalette();
    }
    void SetPanel(bool show,bool favoritesOnly){
        HideBubble();expanded=show;savedTab=favoritesOnly;panel.Visible=show;
        openList.Active=show&&!savedTab;openSaved.Active=show&&savedTab;
        Filter(-1);PlacePalette();
    }
    void PlacePalette(){
        WindowBounds wb;var work=Screen.FromHandle(host==IntPtr.Zero?Handle:host).WorkingArea;
        var anchor=GetWindowRect(host,out wb)?Rectangle.Intersect(work,Rectangle.FromLTRB(wb.L,wb.T,wb.R,wb.B)):work;
        if(anchor.IsEmpty)anchor=work;
        const int rw=52,rh=182,gap=8;
        int pw=Math.Min(346,anchor.Width-rw-gap),ph=Math.Min(470,anchor.Height-8);
        bool showPanel=expanded && pw>=264 && ph>=240;
        int x=Clamp(anchor.Right-rw-8+offset.X,anchor.Left,anchor.Right-rw);
        int y=Clamp(anchor.Top+(anchor.Height-rh)/2+offset.Y,anchor.Top,anchor.Bottom-rh);
        if(showPanel && x-anchor.Left<pw+gap && anchor.Right-x-rw<pw+gap){
            x=x+rw/2<anchor.Left+anchor.Width/2?anchor.Left:anchor.Right-rw;
        }
        var r=new Rectangle(x,y,rw,rh);
        int px=x-pw-gap;if(px<anchor.Left)px=x+rw+gap;
        var p=new Rectangle(px,Clamp(y+(rh-ph)/2,anchor.Top,anchor.Bottom-ph),Math.Max(264,pw),Math.Max(240,ph));
        var bounds=showPanel?Rectangle.Union(p,r):r;
        var rr=new Rectangle(r.X-bounds.X,r.Y-bounds.Y,rw,rh);
        var pr=new Rectangle(p.X-bounds.X,p.Y-bounds.Y,p.Width,p.Height);
        panel.Visible=showPanel;
        if(Bounds==bounds && rail.Bounds==rr && (!showPanel || panel.Bounds==pr) && Region!=null)return;
        HideBubble();
        pw=p.Width;ph=p.Height;
        SuspendLayout();Bounds=bounds;rail.Bounds=rr;panel.Bounds=pr;
        scan.SetBounds(pw-124,9,78,30);closePanel.SetBounds(pw-42,9,30,30);
        searchBox.SetBounds(13,51,pw-26,35);search.SetBounds(10,8,pw-80,22);placeholder.Bounds=search.Bounds;clearSearch.SetBounds(searchBox.Width-31,4,26,26);
        allTab.SetBounds(13,93,94,28);favTab.SetBounds(111,93,85,28);
        listView.SetBounds(8,128,pw-16,ph-164);empty.Bounds=listView.Bounds;
        status.SetBounds(12,ph-31,pw-24,25);
        using(var path=Round(rr,25)){if(showPanel)using(var pp=Round(pr,18)){path.AddPath(pp,false);}
            var old=Region;Region=new Region(path);if(old!=null)old.Dispose();}
        ResumeLayout();
    }
    void Filter(int selection){
        HideBubble();int top=rows.Items.Count==0?0:rows.TopIndex;
        var q=search.Text.Trim();rows.BeginUpdate();
        try{rows.Items.Clear();
            for(int i=0;i<catalog.Count;i++){
                string prompt=catalog[i].Prompt;
                if((savedTab&&!marked.Contains(i)) || prompt.IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
                int n=rows.Items.Add(new Row{Index=i,Prompt=prompt});if(i==selection)rows.SelectedIndex=n;
            }
            if(rows.Items.Count>0)rows.TopIndex=Math.Min(selection>=0?top:0,rows.Items.Count-1);
        }finally{rows.EndUpdate();}
        listView.Sync();allTab.Text="目录  "+catalog.Count;favTab.Text="收藏  "+marked.Count;allTab.Active=!savedTab;favTab.Active=savedTab;
        empty.Text=q.Length>0?"没有匹配的指令":savedTab?"暂无收藏":"暂无已读取的指令";
        empty.Visible=rows.Items.Count==0;
    }
    void DrawRow(object sender,DrawItemEventArgs e){
        if(e.Index<0||e.Index>=rows.Items.Count)return;
        var g=e.Graphics;var r=e.Bounds;var row=(Row)rows.Items[e.Index];
        bool hot=e.Index==hovered,selected=(e.State&DrawItemState.Selected)!=0;
        g.FillRectangle(Brushes.White,r);g.SmoothingMode=SmoothingMode.AntiAlias;
        if(hot||selected){using(var b=new SolidBrush(hot?Color.FromArgb(232,245,251):Color.FromArgb(242,248,251)))
            using(var path=Round(new Rectangle(r.X+1,r.Y+2,r.Width-2,r.Height-4),10))g.FillPath(b,path);}
        if(row.Index==feedbackIndex){
            var band=new Rectangle(r.Left+2,r.Top+10,4,r.Height-20);
            using(var b=new SolidBrush(status.ForeColor))using(var path=Round(band,2))g.FillPath(b,path);
        }
        TextRenderer.DrawText(g,(row.Index+1).ToString(),Font,new Rectangle(r.X+2,r.Y+10,36,22),Blue,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.LineLimit})
        using(var brush=new SolidBrush(Ink)){
            float h=Font.GetHeight(g)*2+1;
            g.DrawString(row.Prompt,Font,brush,new RectangleF(r.X+41,r.Y+(r.Height-h)/2,r.Width-79,h),fmt);
        }
        float cx=r.Right-18,cy=r.Top+r.Height/2;
        var points=Enumerable.Range(0,10).Select(j=>{double a=j*Math.PI/5-Math.PI/2,d=j%2==0?8:3.7;return new PointF(cx+(float)(Math.Cos(a)*d),cy+(float)(Math.Sin(a)*d));}).ToArray();
        bool saved=marked.Contains(row.Index);
        using(var pen=new Pen(saved?Blue:Muted,1.3f)){if(saved)using(var b=new SolidBrush(Blue))g.FillPolygon(b,points);g.DrawPolygon(pen,points);}
    }
    enum JumpState {Working,Verified,Failed}
    bool settingFeedback;
    int feedbackIndex=-1;
    void MarkFeedbackRow(int index){
        if(index==feedbackIndex)return;
        int previous=feedbackIndex;feedbackIndex=index;
        for(int j=Math.Max(0,rows.TopIndex);j<rows.Items.Count && rows.GetItemRectangle(j).Top<rows.Height;j++){
            var row=(Row)rows.Items[j];if(row.Index==previous || row.Index==index)InvalidateRow(j);
        }
    }
    void ClearFeedback(){
        MarkFeedbackRow(-1);status.BackColor=Color.Transparent;status.ForeColor=Muted;
    }
    void Feedback(JumpState state,int index,string message){
        settingFeedback=true;
        try{
            bool ok=state==JumpState.Verified,fail=state==JumpState.Failed;
            status.BackColor=ok?Color.FromArgb(206,244,225):fail?Color.FromArgb(255,237,220):Tint;
            status.ForeColor=ok?Color.FromArgb(16,102,65):fail?Color.FromArgb(139,70,15):Blue;
            status.Text=(ok?"✓  ":fail?"!  ":"◎  ")+message;
            MarkFeedbackRow(-1);MarkFeedbackRow(index);
        }finally{settingFeedback=false;}
    }
    void InvalidateRow(int i){
        if(i<0 || i>=rows.Items.Count || !rows.IsHandleCreated)return;
        var r=Rectangle.Intersect(rows.ClientRectangle,rows.GetItemRectangle(i));if(r.Width>0 && r.Height>0)rows.Invalidate(r);
    }
    void HideBubble(){if(bubble.Visible)bubble.Hide();shown=-1;int old=hovered;hovered=-1;InvalidateRow(old);}
    void TrackHover(){
        if(!expanded||!Visible||!rows.Visible||dragging||copyMenu.Visible){if(hovered>=0)HideBubble();return;}
        listView.Sync();if(bubble.Visible)bubble.View.Sync();
        var cursor=Cursor.Position;
        if(bubble.Visible && bubble.Bounds.Contains(cursor))return;
        if(bubble.Visible && shown>=0 && shown<rows.Items.Count){
            var cell=rows.RectangleToScreen(rows.GetItemRectangle(shown));
            int bridgeLeft=Math.Min(cell.Left,bubble.Right),right=Math.Max(cell.Right,bubble.Left);
            if(cursor.Y>=cell.Top && cursor.Y<cell.Bottom && cursor.X>=bridgeLeft && cursor.X<=right &&
               !rows.RectangleToScreen(rows.ClientRectangle).Contains(cursor))return;
        }
        var pt=rows.PointToClient(cursor);
        int n=rows.ClientRectangle.Contains(pt)?rows.IndexFromPoint(pt):-1;
        if(n!=hovered){HideBubble();hovered=n;hoverSince=Environment.TickCount;InvalidateRow(n);}
        if(n<0||shown==n||unchecked(Environment.TickCount-(int)hoverSince)<300)return;
        var row=(Row)rows.Items[n];var work=Screen.FromPoint(cursor).WorkingArea;
        var item=rows.RectangleToScreen(rows.GetItemRectangle(n));int w=Math.Min(348,work.Width),maxH=Math.Max(80,work.Height-20);
        int h=Clamp(TextRenderer.MeasureText(row.Prompt,bubble.Body.Font,new Size(w-44,int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl).Height+38,76,maxH);
        var left=panel.PointToScreen(Point.Empty).X;
        int x=left-w;if(x<work.Left)x=Clamp(panel.PointToScreen(new Point(panel.Width,0)).X,work.Left,work.Right-w);
        bubble.Bounds=new Rectangle(x,Clamp(item.Top,work.Top,work.Bottom-h),w,h);
        using(var path=Round(new Rectangle(0,0,w,h),12)){var old=bubble.Region;bubble.Region=new Region(path);if(old!=null)old.Dispose();}
        bubble.Body.Text=row.Prompt;bubble.Body.Select(0,0);bubble.Body.ScrollToCaret();shown=n;bubble.Show(this);bubble.View.Sync();
    }
}





