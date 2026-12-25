# A small window to try eeh on. Does not take the focus, closes itself after 40 seconds.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing 'public class QuietForm : System.Windows.Forms.Form { protected override bool ShowWithoutActivation { get { return true; } } }'
$f = New-Object QuietForm; $f.Text = 'EEH Test'; $f.Size = '460,300'; $f.StartPosition = 'Manual'; $f.Location = '40,40'
$font = New-Object Drawing.Font('Segoe UI', 12)
$l = New-Object Windows.Forms.Label; $l.Text = 'Status: ready'; $l.Font = $font; $l.AutoSize = $true; $l.Location = '20,20'
$k = New-Object Windows.Forms.TextBox; $k.AccessibleName = 'Name'; $k.Location = '20,60'; $k.Width = 200
$s = New-Object Windows.Forms.TextBox; $s.AccessibleName = 'Password'; $s.UseSystemPasswordChar = $true; $s.Location = '20,95'; $s.Width = 200
$t = New-Object Windows.Forms.Label; $t.Text = 'Card 4012 8888 8888 1881'; $t.Font = $font; $t.AutoSize = $true; $t.Location = '20,125'
$c = New-Object Windows.Forms.CheckBox; $c.Text = 'Remember me'; $c.AutoSize = $true; $c.Location = '20,160'
$b = New-Object Windows.Forms.Button; $b.Text = 'Save'; $b.Location = '20,195'; $b.Add_Click({ $l.Text = 'Saved: ' + $k.Text })
$d1 = New-Object Windows.Forms.Button; $d1.Text = 'Delete'; $d1.Location = '130,195'
$d2 = New-Object Windows.Forms.Button; $d2.Text = 'Delete'; $d2.Location = '240,195'
$p = New-Object Windows.Forms.Label; $p.Text = 'Paint'; $p.Font = $font; $p.AutoSize = $true; $p.Location = '340,60'; $p.Add_Click({ $l.Text = 'Painted' })
$f.Controls.AddRange(@($l, $k, $s, $t, $c, $b, $d1, $d2, $p))
$z = New-Object Windows.Forms.Timer; $z.Interval = 40000; $z.Add_Tick({ $f.Close() }); $z.Start()
[Windows.Forms.Application]::Run($f)
