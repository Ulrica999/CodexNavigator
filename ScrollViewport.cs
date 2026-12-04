using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class Navigator
{
    // Clip the native scrollbar outside this viewport. The native control still
    // handles text selection, keyboard scrolling and the system wheel settings.
    sealed class ScrollViewport : Panel
    {
        readonly Control content;
        readonly SlimThumb thumb;
        readonly Func<int> readPosition,readMaximum;
        readonly Action<int> setPosition;
        public ScrollViewport(Control control,Func<int> position,Func<int> maximum,Action<int> move){
            content=control;readPosition=position;readMaximum=maximum;setPosition=move;
            BackColor=Color.White;Controls.Add(content);
            thumb=new SlimThumb(this);Controls.Add(thumb);thumb.BringToFront();
        }
        protected override void OnLayout(LayoutEventArgs e){
            base.OnLayout(e);if(thumb==null)return;
            int w=Math.Max(1,ClientSize.Width-10);
            // Native controls reserve their full system scrollbar width, even at
            // high DPI. The slim control covers the remaining visible strip.
            content.SetBounds(0,0,w+SystemInformation.VerticalScrollBarWidth,ClientSize.Height);
            thumb.SetBounds(w,0,10,ClientSize.Height);Sync();
        }
        public void Sync(){if(thumb!=null && content.IsHandleCreated)thumb.Sync();}
        sealed class SlimThumb : Control
        {
            readonly ScrollViewport view;
            Rectangle bar;int maximum,value,grab;
            bool over,held;
            public SlimThumb(ScrollViewport owner){view=owner;DoubleBuffered=true;TabStop=false;BackColor=Color.White;AccessibleName="垂直滚动";AccessibleRole=AccessibleRole.ScrollBar;}
            public void Sync(){
                maximum=Math.Max(0,view.readMaximum());value=Clamp(view.readPosition(),0,maximum);
                int h=Math.Min(Height-4,Math.Max(23,Math.Min(56,(int)((long)Height*Height/Math.Max(1L,(long)Height+maximum)))));
                var next=maximum==0 || h<4?Rectangle.Empty:new Rectangle(Width-6,2+(int)Math.Round((Height-4-h)*(double)value/maximum),3,h);
                if(bar!=next){bar=next;Invalidate();}
            }
            protected override void OnPaint(PaintEventArgs e){
                if(bar.IsEmpty)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var b=new SolidBrush(over||held?Color.FromArgb(164,195,211):Color.FromArgb(211,227,236)))
                using(var path=Round(bar,2))e.Graphics.FillPath(b,path);
            }
            protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnMouseDown(MouseEventArgs e){
                if(e.Button!=MouseButtons.Left||bar.IsEmpty)return;
                held=true;Capture=true;grab=e.Y>=bar.Top && e.Y<bar.Bottom?e.Y-bar.Top:bar.Height/2;MoveThumb(e.Y);
            }
            void MoveThumb(int y){
                int track=Height-4-bar.Height;if(track<=0)return;
                view.setPosition((int)Math.Round(Clamp(y-grab-2,0,track)*(double)maximum/track));Sync();
            }
            protected override void OnMouseMove(MouseEventArgs e){if(held)MoveThumb(e.Y);base.OnMouseMove(e);}
            protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture){held=false;Invalidate();}base.OnMouseCaptureChanged(e);}
            protected override void OnMouseUp(MouseEventArgs e){Capture=false;base.OnMouseUp(e);}
            protected override void OnMouseWheel(MouseEventArgs e){
                Send(view.content.Handle,0x20A,new IntPtr(e.Delta<<16),IntPtr.Zero);Sync();
            }
        }
    }
    [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern IntPtr Send(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern IntPtr SendPoint(IntPtr h,int msg,IntPtr w,ref Point point);
    [StructLayout(LayoutKind.Sequential)]struct ScrollInfo {public uint size,mask;public int min,max;public uint page;public int pos,track;}
    [DllImport("user32.dll")]static extern bool GetScrollInfo(IntPtr h,int which,ref ScrollInfo info);
    static ScrollInfo Metrics(Control c){
        var info=new ScrollInfo{size=(uint)Marshal.SizeOf(typeof(ScrollInfo)),mask=7};
        if(c.IsHandleCreated)GetScrollInfo(c.Handle,1,ref info);return info;
    }
    static int Limit(Control c){var s=Metrics(c);return Math.Max(0,s.max-(int)s.page+1);}
    sealed class CopyRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            var size=e.Item.Size;
            var bounds=new Rectangle(32,0,Math.Max(1,size.Width-36),size.Height);
            TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,bounds,Ink,
                TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.NoPrefix);
            if(e.Item.Image!=null)e.Graphics.DrawImage(e.Item.Image,9,(size.Height-18)/2,18,18);
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){Surface(e.Graphics,new Rectangle(0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1),10);}
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(!e.Item.Selected)return;
            using(var p=Round(new Rectangle(1,1,e.Item.Width-2,e.Item.Height-2),7))
            using(var b=new SolidBrush(Tint)){e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.FillPath(b,p);}
        }
    }
}
