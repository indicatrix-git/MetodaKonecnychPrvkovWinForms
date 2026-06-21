using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Soft3D
{
    // =============================================================
    //  HLAVNÝ FORMULÁR – celé UI je postavené v kóde (bez designera),
    //  aby sa projekt dal jednoducho skopírovať a spustiť.
    // =============================================================
    public class MainForm : Form
    {
        private PictureBox _canvas;
        private FastBitmap _fb;
        private readonly Camera _cam = new Camera();
        private readonly Renderer _renderer = new Renderer();
        private readonly List<Model3D> _models = new List<Model3D>();

        private Color _modelColor = Color.FromArgb(210, 170, 90);

        // ovládacie prvky
        private NumericUpDown nPosX, nPosY, nPosZ, nYaw, nPitch, nRoll, nFov, nNear, nFar;
        private NumericUpDown nMx, nMy, nMz, nMrx, nMry, nMrz, nMsx, nMsy, nMsz;
        private NumericUpDown nMoveStep, nAngleStep;
        private ComboBox cbModel, cbMode;
        private CheckBox chkGrid, chkCull, chkAuto, chkTexture;
        private Label lblTexInfo;
        private bool _suppress = false;

        // --- FEM / MKP stav ---
        private readonly FemParameters _femP = new FemParameters();
        private FemResult _femResult;
        private Model3D _femModel;          // deformovaný + zafarbený model na vykreslenie
        private bool _femActive = false;
        private NumericUpDown nFpx, nFpy, nFpz, nFdx, nFdy, nFdz, nForce, nTension, nDispScale;
        private CheckBox chkFixBnd, chkPick, chkStress, chkAutoScale;
        private Label lblFem;

        // Pevné rozmery plátna (žiadne dokovanie, žiadne prepočty veľkosti)
        private const int CanvasW = 850;
        private const int CanvasH = 760;

        public MainForm()
        {
            Text = "Soft3D – softvérový 3D renderer (stredové premietanie)";
            ClientSize = new Size(1200, 760);            // pevná vnútorná plocha
            FormBorderStyle = FormBorderStyle.FixedSingle; // okno sa nedá ťahať za rohy
            MaximizeBox = false;                          // bez maximalizácie
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;            // aby formulár chytal šípky
            DoubleBuffered = true;

            BuildUi();
            BuildScene();
            HookKeys();
            SyncControlsFromState();
        }

        // -------------------- UI --------------------
        private void BuildUi()
        {
            // ŽIADNY Dock – všetko v absolútnych pozíciách.
            // Plátno vľavo: (0,0), rozmer 850 x 760.
            _canvas = new PictureBox
            {
                Location = new Point(0, 0),
                Size = new Size(CanvasW, CanvasH),
                BackColor = Color.Black,
                SizeMode = PictureBoxSizeMode.Normal
            };

            // Ovládací panel vpravo: (850,0), šírka 350, výška 760.
            var side = new FlowLayoutPanel
            {
                Location = new Point(CanvasW, 0),
                Size = new Size(350, CanvasH),
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = SystemColors.Control,
                Padding = new Padding(8)
            };

            // --- výber modelu ---
            side.Controls.Add(Header("Model"));
            cbModel = new ComboBox { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
            cbModel.Items.AddRange(ModelFactory.Names);
            cbModel.SelectedIndex = 0;
            cbModel.SelectedIndexChanged += (s, e) => { ClearFem(); BuildScene(); Recalc(); };
            side.Controls.Add(cbModel);

            // --- režim zobrazenia ---
            side.Controls.Add(Header("Režim zobrazenia"));
            cbMode = new ComboBox { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
            cbMode.Items.AddRange(new object[] { "Wireframe", "Solid mesh", "Wireframe + Solid" });
            cbMode.SelectedIndex = 2;
            cbMode.SelectedIndexChanged += (s, e) =>
            {
                _renderer.Mode = (RenderMode)cbMode.SelectedIndex;
                Recalc();
            };
            side.Controls.Add(cbMode);

            // --- kamera: pozícia ---
            side.Controls.Add(Header("Kamera – pozícia (X, Y, Z)"));
            side.Controls.Add(Row(out nPosX, "X", -999, 999, 0.1, OnCamChanged,
                                  out nPosY, "Y", -999, 999, 0.1, OnCamChanged,
                                  out nPosZ, "Z", -999, 999, 0.1, OnCamChanged));

            // --- kamera: rotácia ---
            side.Controls.Add(Header("Kamera – rotácia (Yaw, Pitch, Roll °)"));
            side.Controls.Add(Row(out nYaw, "Y", -360, 360, 1, OnCamChanged,
                                  out nPitch, "P", -360, 360, 1, OnCamChanged,
                                  out nRoll, "R", -360, 360, 1, OnCamChanged));

            // --- kamera: optika ---
            side.Controls.Add(Header("Kamera – optika"));
            side.Controls.Add(Row(out nFov, "FOV", 5, 175, 1, OnCamChanged,
                                  out nNear, "Near", 0.01, 10, 0.01, OnCamChanged,
                                  out nFar, "Far", 10, 5000, 10, OnCamChanged));

            // --- pohyb / krok ---
            side.Controls.Add(Header("Krok pohybu / rotácie"));
            side.Controls.Add(Row2(out nMoveStep, "posun", 0.05, 50, 0.05, 0.5,
                                   out nAngleStep, "uhol °", 1, 90, 1, 5));

            // --- tlačidlá panning ---
            side.Controls.Add(Header("Panning (relatívne ku kamere)"));
            side.Controls.Add(ButtonGrid(new[]
            {
                Btn("◀ vľavo",  () => { _cam.MoveRight(-Step()); AfterCam(); }),
                Btn("vpravo ▶", () => { _cam.MoveRight(Step());  AfterCam(); }),
                Btn("▲ vpred",  () => { _cam.MoveForward(Step()); AfterCam(); }),
                Btn("▼ vzad",   () => { _cam.MoveForward(-Step());AfterCam(); }),
                Btn("hore +",   () => { _cam.MoveUp(Step());  AfterCam(); }),
                Btn("dole −",   () => { _cam.MoveUp(-Step()); AfterCam(); }),
            }));

            // --- tlačidlá rotácia ---
            side.Controls.Add(Header("Rotácia kamery podľa osí"));
            side.Controls.Add(ButtonGrid(new[]
            {
                Btn("Yaw +",   () => { _cam.Yaw   += Ang(); AfterCam(); }),
                Btn("Yaw −",   () => { _cam.Yaw   -= Ang(); AfterCam(); }),
                Btn("Pitch +", () => { _cam.Pitch += Ang(); AfterCam(); }),
                Btn("Pitch −", () => { _cam.Pitch -= Ang(); AfterCam(); }),
                Btn("Roll +",  () => { _cam.Roll  += Ang(); AfterCam(); }),
                Btn("Roll −",  () => { _cam.Roll  -= Ang(); AfterCam(); }),
            }));

            side.Controls.Add(Btn("Reset kamery", () =>
            {
                _cam.Position = new Vector3(0, 2, 8);
                _cam.Yaw = _cam.Pitch = _cam.Roll = 0;
                _cam.FovYdeg = 60; _cam.Near = 0.1; _cam.Far = 500;
                SyncControlsFromState(); Recalc();
            }, 300));

            // --- transformácia modelu ---
            side.Controls.Add(Header("Model – pozícia"));
            side.Controls.Add(Row(out nMx, "X", -99, 99, 0.1, OnModelChanged,
                                  out nMy, "Y", -99, 99, 0.1, OnModelChanged,
                                  out nMz, "Z", -99, 99, 0.1, OnModelChanged));
            side.Controls.Add(Header("Model – rotácia (°)"));
            side.Controls.Add(Row(out nMrx, "X", -360, 360, 1, OnModelChanged,
                                  out nMry, "Y", -360, 360, 1, OnModelChanged,
                                  out nMrz, "Z", -360, 360, 1, OnModelChanged));
            side.Controls.Add(Header("Model – mierka"));
            side.Controls.Add(Row(out nMsx, "X", 0.1, 20, 0.1, OnModelChanged,
                                  out nMsy, "Y", 0.1, 20, 0.1, OnModelChanged,
                                  out nMsz, "Z", 0.1, 20, 0.1, OnModelChanged));

            // --- farby ---
            side.Controls.Add(Header("Farby"));
            side.Controls.Add(Btn("Farba modelu", () => PickColor(c => { _modelColor = c; _models[0].SetAllColors(c); Recalc(); }), 300));
            side.Controls.Add(Btn("Farba pozadia", () => PickColor(c => { _renderer.Background = c; Recalc(); }), 300));
            side.Controls.Add(Btn("Farba wireframe", () => PickColor(c => { _renderer.WireColor = c; Recalc(); }), 300));
            side.Controls.Add(Btn("Farba mriežky", () => PickColor(c => { _renderer.GridColor = c; Recalc(); }), 300));

            // --- textúra ---
            side.Controls.Add(Header("Textúra"));
            side.Controls.Add(Btn("Načítať obrázok textúry…", () => LoadTexture(), 300));
            chkTexture = new CheckBox { Text = "Zobraziť s textúrou", Checked = false, Width = 300, Enabled = false };
            chkTexture.CheckedChanged += (s, e) => { _renderer.UseTexture = chkTexture.Checked; Recalc(); };
            side.Controls.Add(chkTexture);
            lblTexInfo = new Label { Text = "(žiadna textúra načítaná)", AutoSize = false, Width = 300, Height = 18, ForeColor = Color.Gray };
            side.Controls.Add(lblTexInfo);

            // --- prepínače ---
            side.Controls.Add(Header("Scéna"));
            chkGrid = new CheckBox { Text = "Zobraziť 3D mriežku", Checked = true, Width = 300 };
            chkGrid.CheckedChanged += (s, e) => { _renderer.ShowGrid = chkGrid.Checked; Recalc(); };
            side.Controls.Add(chkGrid);

            chkCull = new CheckBox { Text = "Orezať zadné steny (backface)", Checked = false, Width = 300 };
            chkCull.CheckedChanged += (s, e) => { _renderer.BackfaceCull = chkCull.Checked; Recalc(); };
            side.Controls.Add(chkCull);

            chkAuto = new CheckBox { Text = "Automaticky prepočítať", Checked = true, Width = 300 };
            side.Controls.Add(chkAuto);

            side.Controls.Add(Btn("PREPOČÍTAŤ", () => Render(), 300, true));

            // --- MKP / FEM analýza ---
            side.Controls.Add(Header("MKP / FEM analýza"));
            side.Controls.Add(new Label { Text = "Bod pôsobenia sily (X, Y, Z):", Width = 300, Height = 16 });
            side.Controls.Add(Row(out nFpx, "X", -99, 99, 0.1, OnFemChanged,
                                  out nFpy, "Y", -99, 99, 0.1, OnFemChanged,
                                  out nFpz, "Z", -99, 99, 0.1, OnFemChanged));
            side.Controls.Add(new Label { Text = "Smer sily (X, Y, Z):", Width = 300, Height = 16 });
            side.Controls.Add(Row(out nFdx, "X", -10, 10, 0.1, OnFemChanged,
                                  out nFdy, "Y", -10, 10, 0.1, OnFemChanged,
                                  out nFdz, "Z", -10, 10, 0.1, OnFemChanged));
            side.Controls.Add(new Label { Text = "Sila F [N] · Tuhosť T · Mierka:", Width = 300, Height = 16 });
            side.Controls.Add(Row(out nForce, "F", 0, 100000, 5, OnFemChanged,
                                  out nTension, "T", 0.1, 100000, 5, OnFemChanged,
                                  out nDispScale, "×", 0.01, 1000, 0.1, OnFemChanged));
            // predvolené hodnoty
            _suppress = true;
            nFdy.Value = 1; nForce.Value = 40; nTension.Value = 50; nDispScale.Value = 1;
            _suppress = false;

            chkFixBnd = new CheckBox { Text = "Votknúť okraj (w = 0)", Checked = true, Width = 300 };
            chkFixBnd.CheckedChanged += OnFemChanged;
            side.Controls.Add(chkFixBnd);

            chkStress = new CheckBox { Text = "Farbiť podľa napätia (inak priehyb)", Checked = false, Width = 300 };
            chkStress.CheckedChanged += OnFemChanged;
            side.Controls.Add(chkStress);

            chkAutoScale = new CheckBox { Text = "Auto-mierka deformácie", Checked = true, Width = 300 };
            chkAutoScale.CheckedChanged += OnFemChanged;
            side.Controls.Add(chkAutoScale);

            chkPick = new CheckBox { Text = "Zadať bod sily myšou (klik na model)", Checked = false, Width = 300 };
            side.Controls.Add(chkPick);

            side.Controls.Add(ButtonGrid(new[]
            {
                Btn("Spustiť FEM", () => RunFem(), 150, true),
                Btn("Zrušiť FEM",  () => ClearFem(), 144),
            }));
            lblFem = new Label { Text = "(FEM neaktívne)", AutoSize = false, Width = 320, Height = 48, ForeColor = Color.DimGray };
            side.Controls.Add(lblFem);

            // priame pridanie – bez dokovania, bez kontajnerov
            Controls.Add(_canvas);
            Controls.Add(side);

            // klik myšou na plátno = výber bodu sily (ak je zapnutý režim)
            _canvas.MouseDown += Canvas_MouseDown;
        }

        // -------------------- pomocníci UI --------------------
        private Label Header(string t) => new Label
        {
            Text = t,
            AutoSize = false,
            Width = 320,
            Height = 22,
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 10, 0, 2)
        };

        private Button Btn(string text, Action onClick, int width = 96, bool accent = false)
        {
            var b = new Button { Text = text, Width = width, Height = 30, Margin = new Padding(2) };
            if (accent) { b.BackColor = Color.FromArgb(70, 130, 200); b.ForeColor = Color.White; }
            b.Click += (s, e) => onClick();
            return b;
        }

        private FlowLayoutPanel ButtonGrid(Button[] buttons)
        {
            var p = new FlowLayoutPanel { Width = 320, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
            foreach (var b in buttons) p.Controls.Add(b);
            return p;
        }

        private NumericUpDown MakeNum(decimal min, decimal max, double inc, EventHandler onChange)
        {
            var n = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = 2,
                Increment = (decimal)inc,
                Width = 86,
                Margin = new Padding(2)
            };
            n.ValueChanged += onChange;
            return n;
        }

        // riadok s 3 číselníkmi + popismi
        private FlowLayoutPanel Row(out NumericUpDown a, string la, double amin, double amax, double ainc, EventHandler ah,
                                    out NumericUpDown b, string lb, double bmin, double bmax, double binc, EventHandler bh,
                                    out NumericUpDown c, string lc, double cmin, double cmax, double cinc, EventHandler ch)
        {
            var p = new FlowLayoutPanel { Width = 320, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            a = MakeNum((decimal)amin, (decimal)amax, ainc, ah);
            b = MakeNum((decimal)bmin, (decimal)bmax, binc, bh);
            c = MakeNum((decimal)cmin, (decimal)cmax, cinc, ch);
            p.Controls.Add(new Label { Text = la, Width = 16, TextAlign = ContentAlignment.MiddleCenter }); p.Controls.Add(a);
            p.Controls.Add(new Label { Text = lb, Width = 16, TextAlign = ContentAlignment.MiddleCenter }); p.Controls.Add(b);
            p.Controls.Add(new Label { Text = lc, Width = 16, TextAlign = ContentAlignment.MiddleCenter }); p.Controls.Add(c);
            return p;
        }

        private FlowLayoutPanel Row2(out NumericUpDown a, string la, double amin, double amax, double ainc, double aval,
                                     out NumericUpDown b, string lb, double bmin, double bmax, double binc, double bval)
        {
            var p = new FlowLayoutPanel { Width = 320, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            a = MakeNum((decimal)amin, (decimal)amax, ainc, (s, e) => { }); a.Value = (decimal)aval;
            b = MakeNum((decimal)bmin, (decimal)bmax, binc, (s, e) => { }); b.Value = (decimal)bval;
            p.Controls.Add(new Label { Text = la, Width = 44, TextAlign = ContentAlignment.MiddleRight }); p.Controls.Add(a);
            p.Controls.Add(new Label { Text = lb, Width = 44, TextAlign = ContentAlignment.MiddleRight }); p.Controls.Add(b);
            return p;
        }

        // -------------------- MKP / FEM --------------------
        private void OnFemChanged(object s, EventArgs e)
        {
            if (_suppress) return;
            if (_femActive) RunFem();   // prepočítaj len ak je FEM aktívne
        }

        private void RunFem()
        {
            if (_models.Count == 0) return;
            var mesh = _models[0];

            _femP.ForcePointLocal = new Vector3((double)nFpx.Value, (double)nFpy.Value, (double)nFpz.Value);
            _femP.ForceDir = new Vector3((double)nFdx.Value, (double)nFdy.Value, (double)nFdz.Value);
            _femP.ForceN = (double)nForce.Value;
            _femP.Tension = (double)nTension.Value;
            _femP.FixBoundary = chkFixBnd.Checked;
            _femP.ColorByStress = chkStress.Checked;

            try
            {
                _femResult = FemSolver.Solve(mesh, _femP);
            }
            catch (Exception ex)
            {
                MessageBox.Show("FEM výpočet zlyhal:\n" + ex.Message, "FEM",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // mierka deformácie: auto = max priehyb na ~25 % veľkosti modelu
            double scale = (double)nDispScale.Value;
            if (chkAutoScale.Checked)
            {
                double size = ModelSize(mesh);
                double autoS = (_femResult.MaxDisp > 1e-12) ? (0.25 * size / _femResult.MaxDisp) : 1.0;
                scale = autoS * (double)nDispScale.Value;
            }

            _femModel = FemSolver.BuildDeformed(mesh, _femResult, scale);
            _femActive = true;
            lblFem.ForeColor = Color.Black;
            lblFem.Text = string.Format(
                "FEM aktívne · uzol sily #{0}\nmax priehyb w = {1:0.000}\nmax napätie = {2:0.00}",
                _femResult.LoadVertex, _femResult.MaxDisp, _femResult.MaxStress);
            Render();
        }

        private void ClearFem()
        {
            _femActive = false;
            _femModel = null;
            _femResult = null;
            lblFem.ForeColor = Color.DimGray;
            lblFem.Text = "(FEM neaktívne)";
            Render();
        }

        private static double ModelSize(Model3D m)
        {
            double r = 0;
            foreach (var v in m.Vertices)
                r = Math.Max(r, Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z))));
            return r > 1e-6 ? 2 * r : 1.0;
        }

        // klik na plátno → lúč z kamery → priesečník s modelom → bod sily
        private void Canvas_MouseDown(object sender, MouseEventArgs e)
        {
            if (!chkPick.Checked || _models.Count == 0) return;

            // pixel → NDC
            double ndcx = (e.X / (double)CanvasW) * 2.0 - 1.0;
            double ndcy = 1.0 - (e.Y / (double)CanvasH) * 2.0;
            double aspect = (double)CanvasW / CanvasH;
            double tanHalf = Math.Tan(_cam.FovYdeg * Math.PI / 180.0 / 2.0);

            // smer lúča vo svete z bázy kamery
            double vx = ndcx * aspect * tanHalf;
            double vy = ndcy * tanHalf;
            Vector3 dir = (_cam.Right() * vx + _cam.Up() * vy + _cam.Forward()).Normalized();

            if (FemSolver.Pick(_models[0], _cam.Position, dir, out Vector3 hitWorld))
            {
                Vector3 local = _models[0].WorldToLocal(hitWorld);
                _suppress = true;
                SetNum(nFpx, local.X); SetNum(nFpy, local.Y); SetNum(nFpz, local.Z);
                _suppress = false;
                RunFem();   // klik = rovno prepočítaj a zobraz
            }
        }

        // farebná legenda (modrá dole = min, červená hore = max) priamo do bufferu
        private void DrawFemLegend(FastBitmap fb)
        {
            int x0 = 16, y0 = fb.Height - 200, w = 22, h = 170;
            for (int yy = 0; yy < h; yy++)
            {
                double t = 1.0 - yy / (double)(h - 1); // hore = 1 (červená)
                int col = FemSolver.ColorMap(t).ToArgb();
                for (int xx = 0; xx < w; xx++) fb.SetPixel(x0 + xx, y0 + yy, col);
            }
            // rámik
            int black = Color.Black.ToArgb();
            for (int yy = -1; yy <= h; yy++) { fb.SetPixel(x0 - 1, y0 + yy, black); fb.SetPixel(x0 + w, y0 + yy, black); }
            for (int xx = -1; xx <= w; xx++) { fb.SetPixel(x0 + xx, y0 - 1, black); fb.SetPixel(x0 + xx, y0 + h, black); }
        }

        private void PickColor(Action<Color> apply)
        {
            using (var dlg = new ColorDialog())
                if (dlg.ShowDialog() == DialogResult.OK) apply(dlg.Color);
        }

        // Načítanie obrázku ako textúry a jej namapovanie na model.
        private void LoadTexture()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "Obrázky|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Všetky súbory|*.*";
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try
                {
                    // obrázok hneď skopírujeme do textúry a súbor uvoľníme
                    using (var img = Image.FromFile(dlg.FileName))
                        _renderer.Texture = new Texture(img);

                    chkTexture.Enabled = true;
                    chkTexture.Checked = true;     // po načítaní rovno zapni
                    _renderer.UseTexture = true;
                    lblTexInfo.Text = System.IO.Path.GetFileName(dlg.FileName);
                    lblTexInfo.ForeColor = Color.Black;
                    Recalc();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Nepodarilo sa načítať obrázok:\n" + ex.Message,
                        "Textúra", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        // -------------------- stav <-> ovládacie prvky --------------------
        private double Step() => (double)nMoveStep.Value;
        private double Ang() => (double)nAngleStep.Value * Math.PI / 180.0;

        private void OnCamChanged(object s, EventArgs e)
        {
            if (_suppress) return;
            _cam.Position = new Vector3((double)nPosX.Value, (double)nPosY.Value, (double)nPosZ.Value);
            _cam.Yaw = (double)nYaw.Value * Math.PI / 180.0;
            _cam.Pitch = (double)nPitch.Value * Math.PI / 180.0;
            _cam.Roll = (double)nRoll.Value * Math.PI / 180.0;
            _cam.FovYdeg = (double)nFov.Value;
            _cam.Near = (double)nNear.Value;
            _cam.Far = (double)nFar.Value;
            Recalc();
        }

        private void OnModelChanged(object s, EventArgs e)
        {
            if (_suppress || _models.Count == 0) return;
            var m = _models[0];
            m.Position = new Vector3((double)nMx.Value, (double)nMy.Value, (double)nMz.Value);
            m.RotationDeg = new Vector3((double)nMrx.Value, (double)nMry.Value, (double)nMrz.Value);
            m.Scale = new Vector3((double)nMsx.Value, (double)nMsy.Value, (double)nMsz.Value);
            if (_femActive) RunFem();
            Recalc();
        }

        // bezpečné nastavenie hodnoty číselníka (orezanie do povoleného rozsahu,
        // inak by NumericUpDown.Value vyhodil výnimku)
        private static void SetNum(NumericUpDown n, double v)
        {
            decimal d = (decimal)v;
            if (d < n.Minimum) d = n.Minimum;
            if (d > n.Maximum) d = n.Maximum;
            n.Value = d;
        }

        private void SyncControlsFromState()
        {
            _suppress = true;
            // uhly kamery udržujeme v rozsahu (-360, 360), aby pasovali do číselníkov
            _cam.Yaw = WrapAngle(_cam.Yaw);
            _cam.Pitch = WrapAngle(_cam.Pitch);
            _cam.Roll = WrapAngle(_cam.Roll);

            SetNum(nPosX, _cam.Position.X);
            SetNum(nPosY, _cam.Position.Y);
            SetNum(nPosZ, _cam.Position.Z);
            SetNum(nYaw, _cam.Yaw * 180.0 / Math.PI);
            SetNum(nPitch, _cam.Pitch * 180.0 / Math.PI);
            SetNum(nRoll, _cam.Roll * 180.0 / Math.PI);
            SetNum(nFov, _cam.FovYdeg);
            SetNum(nNear, _cam.Near);
            SetNum(nFar, _cam.Far);
            if (_models.Count > 0)
            {
                var m = _models[0];
                SetNum(nMx, m.Position.X); SetNum(nMy, m.Position.Y); SetNum(nMz, m.Position.Z);
                SetNum(nMrx, m.RotationDeg.X); SetNum(nMry, m.RotationDeg.Y); SetNum(nMrz, m.RotationDeg.Z);
                SetNum(nMsx, m.Scale.X); SetNum(nMsy, m.Scale.Y); SetNum(nMsz, m.Scale.Z);
            }
            _suppress = false;
        }

        private static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }

        private void AfterCam()
        {
            SyncControlsFromState();
            Recalc();
        }

        // -------------------- scéna --------------------
        private void BuildScene()
        {
            _models.Clear();
            string name = cbModel != null ? cbModel.SelectedItem.ToString() : "Kocka";
            var model = ModelFactory.Create(name, _modelColor);
            _models.Add(model);
            SyncControlsFromState();
        }

        // -------------------- klávesy (šípky) --------------------
        // ProcessCmdKey zachytí šípky skôr, než ich spracuje zameraný číselník,
        // takže kamera reaguje vždy.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up: _cam.MoveForward(Step()); AfterCam(); return true;
                case Keys.Down: _cam.MoveForward(-Step()); AfterCam(); return true;
                case Keys.Left: _cam.MoveRight(-Step()); AfterCam(); return true;
                case Keys.Right: _cam.MoveRight(Step()); AfterCam(); return true;
                case Keys.PageUp: _cam.MoveUp(Step()); AfterCam(); return true;
                case Keys.PageDown: _cam.MoveUp(-Step()); AfterCam(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void HookKeys()
        {
            // ponechané prázdne – pohyb šípkami rieši ProcessCmdKey vyššie
        }

        // -------------------- vykreslenie --------------------
        // Buffer má pevný rozmer plátna (850 x 760). Nič sa neprepočítava.
        private void EnsureBuffer()
        {
            if (_fb == null || _fb.Width != CanvasW || _fb.Height != CanvasH)
                _fb = new FastBitmap(CanvasW, CanvasH);
        }

        private void Recalc()
        {
            if (chkAuto != null && chkAuto.Checked) Render();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Odložíme prvé vykreslenie až za dokončenie layoutu (vtedy už má
            // plátno správnu veľkosť). BeginInvoke zaradí akciu na koniec fronty.
            BeginInvoke((Action)(() => Render()));
        }

        private void Render()
        {
            EnsureBuffer();                       // buffer vždy = veľkosť plátna

            if (_femActive && _femModel != null)
            {
                // počas FEM zobrazíme deformovaný + zafarbený model (bez textúry),
                // aby bolo vidno farebné mapovanie napätia / priehybu.
                bool prevTex = _renderer.UseTexture;
                _renderer.UseTexture = false;
                _renderer.Render(_fb, _cam, new List<Model3D> { _femModel });
                _renderer.UseTexture = prevTex;
                DrawFemLegend(_fb);
            }
            else
            {
                _renderer.Render(_fb, _cam, _models);
            }

            _canvas.Image = _fb.ToBitmap();
            _canvas.Invalidate();
        }
    }
}
