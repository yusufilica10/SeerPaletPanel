namespace SeerPaletPanel;

// Logical links between station cards; navigation uses the robot map and station IDs.
public sealed class TransportPaths(int operatorColumns):IDrawable
{
    public void Draw(ICanvas canvas,RectF area)
    {
        canvas.StrokeColor=Color.FromArgb("#72A399");
        canvas.StrokeSize=2;
        float y=area.Height/2;
        float X(int i)=>area.Width*(2*i+1)/6;
        canvas.DrawLine(X(0),y,X(2),y);
        for(int i=0;i<3;i++){
            if(i<operatorColumns)canvas.DrawLine(X(i),0,X(i),y);
            canvas.DrawLine(X(i),y,X(i),area.Height);
            canvas.FillColor=Color.FromArgb("#16786F");canvas.FillCircle(X(i),y,3);
        }
    }
}