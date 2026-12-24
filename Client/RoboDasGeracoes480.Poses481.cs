#if DEBUG
using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Combat;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

// (2026-12-22, o pedido 481) As poses que o jogo escolhe, o membro que some e a tinta por familia, lidos do pixel. Uma celula de 40 pixels por
// boneco, na escala do jogo. As contraprovas ligam o defeito e cobram que a mesma conta reprove.
public partial class RoboDasGeracoes480
{
	private const int Celula481 = 40, PorLinha481 = 32;
	private static readonly Facing[] Rumos481 = [Facing.South, Facing.North, Facing.East, Facing.West];
	private const string FolhaAntiga481 = "res://Assets/Sprites/Character Icons/Demons/DemonForm1.tres";

	private sealed class Mesa481(RoboDasGeracoes480 dono)
	{
		private readonly SubViewport _tela = new()
		{
			Size = new Vector2I(PorLinha481 * Celula481, 1280), World2D = new World2D(), Disable3D = true,
			CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always, RenderTargetClearMode = SubViewport.ClearMode.Always, TransparentBg = true
		};
		private int _n;
		private byte[] _pontos = [];

		internal int Por(CharacterVisual v)
		{
			if (_n == 0) dono.AddChild(_tela);
			v.Position = new Vector2(_n % PorLinha481 * Celula481 + 20, _n / PorLinha481 * Celula481 + 20);
			_tela.AddChild(v);
			return _n++;
		}

		internal async Task Revelar()
		{
			for (int i = 0; i < 2; i++) await dono.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			using var img = _tela.GetTexture().GetImage();
			img.Convert(Image.Format.Rgba8);
			_pontos = img.GetData();
		}

		/// <summary>O ponto (x, y) da celula de 32 deste boneco, em RGBA.</summary>
		internal (int R, int G, int B, int A) Ponto(int boneco, int x, int y)
		{
			int i = ((boneco / PorLinha481 * Celula481 + 4 + y) * PorLinha481 * Celula481 + boneco % PorLinha481 * Celula481 + 4 + x) * 4;
			return (_pontos[i], _pontos[i + 1], _pontos[i + 2], _pontos[i + 3]);
		}

		internal void Fechar() { if (_n > 0) _tela.Free(); else _tela.Dispose(); }
	}

	private CharacterVisual Boneco481(bool mulher = false, bool jovem = false, string raca = "Human", int corpo = 0, string cabelo = "Bald", bool roupa = false,
		Action<Appearance>? ajuste = null)
	{
		var v = new CharacterVisual { ProcessMode = ProcessModeEnum.Disabled };
		var ap = new Appearance { Corpo = corpo, Cabelo = cabelo, Jovem480 = jovem };
		if (roupa) ap.Roupa.Add(new PecaDeRoupa("res://Assets/Sprites/Clothes/" + Regata + ".tres"));
		ajuste?.Invoke(ap);
		AddChild(v);
		v.Vestir(_cat, ap, raca, mulher ? "Female" : "Male");
		RemoveChild(v);
		return v;
	}

	private static AnimatedSprite2D Corpo481(CharacterVisual v) => v.CamadasDeTeste().First(c => c.Nome == "corpo").Sprite;
	private static int Quadro481(CharacterVisual v)
	{
		var s = Corpo481(v);
		return s.SpriteFrames.GetFrameTexture(s.Animation, s.Frame) is AtlasTexture t ? (int)t.Region.Position.Y / 32 * 16 + (int)t.Region.Position.X / 32 : -1;
	}

	// (2026-12-23) O MAPA DE COR VAI NO PEDIDO: quem tem cor escolhida chega com ele pronto. Com o defeito ligado ele tem de ficar de fora.
	private void Mapas481()
	{
		foreach (bool defeito in new[] { true, false })
		{
			var ap = new Appearance { Cabelo = "Bald", Jovem480 = true, CorPele = new Rgb(40, 90, 200) };
			string corpo = _cat.CorpoSprite(ap, "Namekian", "Male");
			Geracoes480.MapaForaDoPedidoDeTeste = defeito;
			CharacterVisual.Adiantar(_cat, ap, "Namekian", "Male");
			Geracoes480.MapaForaDoPedidoDeTeste = false;
			bool pedido = Geracoes480.MapaPedidoDeTeste(corpo, PaletaCorpo481.TemJovem(corpo));
			Provar(pedido != defeito, $"POSES481 mapa de cor no pedido do corpo pintado{(defeito ? " (contraprova)" : "")}: {pedido}, {corpo.GetFile()}");
		}
	}

	private async Task Poses481()
	{
		Mapas481();
		// 1. O REVEZAMENTO: nunca repete, os quatro saem por igual, e o membro perdido nao golpeia.
		int[] vezes = new int[4];
		int g = 0;
		bool repetiu = false;
		for (int i = 0; i < 8000; i++)
		{
			int novo = Protocol.ProximoGolpe(g);
			repetiu |= novo == g;
			vezes[g = novo]++;
		}
		Provar(!repetiu && vezes.All(n => n is > 1700 and < 2300), $"POSES481 revezamento sem repetir [{string.Join(' ', vezes)}]");
		var membros = new[] { MascaraDeFeridas.Membro.BracoDir, MascaraDeFeridas.Membro.BracoEsq, MascaraDeFeridas.Membro.PernaDir, MascaraDeFeridas.Membro.PernaEsq };
		for (int falta = 0; falta < 16; falta++)
		{
			var amp = membros.Where((_, i) => (falta & (1 << i)) != 0).Aggregate(MascaraDeFeridas.Membro.Nenhum, (a, b) => a | b);
			var saiu = new HashSet<int>();
			g = 0;
			for (int i = 0; i < 400; i++) saiu.Add(g = Protocol.ProximoGolpe(g, amp));
			var esperado = Enumerable.Range(0, 4).Where(i => (falta & (1 << i)) == 0).ToHashSet();
			if (esperado.Count == 0) esperado.Add(0);
			Provar(saiu.SetEquals(esperado), $"POSES481 golpe com o membro {amp}: {string.Join(' ', saiu.Order())}");
		}

		// 2. A POSE DE CADA HORA, no corpo novo (homem, mulher, jovem, Namek, Majin) e no antigo.
		foreach (var (nome, v) in new[]
		{
			("homem", Boneco481()), ("mulher", Boneco481(mulher: true)), ("jovem", Boneco481(jovem: true)), ("namek", Boneco481(raca: "Namekian")),
				("majin", Boneco481(raca: "Majin"))
		})
		{
			AddChild(v);
			foreach (Facing dir in Rumos481)
			{
				string lado = "_" + MoveRules.FacingSuffix(dir);
				void Vale(string pose, string rotulo) =>
					Provar(v.AnimacaoDeTeste == pose + lado && v.RotationDegrees == 0, $"POSES481 {nome} {rotulo} {dir}: {v.AnimacaoDeTeste} giro {v.RotationDegrees}");
				v.SetMotion(dir, false);
				string[] golpes = ["attack", "lpunch", "kick", "lkick"];
				for (int i = 0; i < 4; i++) { v.RestartState("attack", .4f, i); Vale(golpes[i], "golpe " + i); }
				v.SetPose(Protocol.Pose.Normal);
				v.Reunindo = true;
				Vale("powerup", "C parado");
				v.SetMotion(dir, true);
				Vale("walk", "C andando");
				v.SetMotion(dir, false);
				v.SetPose(Protocol.Pose.Voando);
				Vale("powerup", "C no ar");
				v.SetPose(Protocol.Pose.Bloqueando);
				Vale("block", "guarda com o C");
				CharacterVisual.SemPowerupDeTeste = true;
				v.SetPose(Protocol.Pose.Normal);
				Provar(v.AnimacaoDeTeste == "default" + lado, $"POSES481 {nome} contraprova do C {dir}");
				CharacterVisual.SemPowerupDeTeste = false;
				v.Reunindo = false;
				v.SetPose(Protocol.Pose.Bloqueando);
				Vale("block", "guarda");
				// arremessado olhando pro lado contrario: o desenho segue o rumo do voo, e o olhar volta depois
				v.SetPose(Protocol.Pose.Normal);
				Facing olhar = Rumos481[(Array.IndexOf(Rumos481, dir) + 1) % 4];
				v.SetMotion(olhar, false);
				v.Arremessar(dir);
				Vale("flight", "arremesso");
				v.SetPose(Protocol.Pose.Nocauteado);
				v.DeitarPor(dir);
				Vale("ko", "nocaute");
				v.GirarPara(Vec2.Zero);
				v.SetPose(Protocol.Pose.Normal);
				Provar(v.AnimacaoDeTeste == "default_" + MoveRules.FacingSuffix(olhar) && v.RotationDegrees == 0,
					$"POSES481 {nome} levanta olhando pra {olhar}: {v.AnimacaoDeTeste}");
				CharacterVisual.GiroNaFolhaNovaDeTeste = true;
				v.Arremessar(dir);
				Provar(dir == Facing.North || v.RotationDegrees != 0, $"POSES481 {nome} contraprova do giro {dir}");
				CharacterVisual.GiroNaFolhaNovaDeTeste = false;
				v.GirarPara(Vec2.Zero);
				v.SetPose(Protocol.Pose.Normal);
				v.SetMotion(dir, false);
			}
			long retrato = v.AssinaturaDeFrente();
			v.PedirEnrage(true);
			Provar(Quadro481(v) == 97, $"POSES481 {nome} superform na furia: quadro {Quadro481(v)}");
			Provar(v.AssinaturaDeFrente() == retrato, $"POSES481 {nome} o retrato da barra nao muda no grito");
			CharacterVisual.RetratoGritaDeTeste = true;
			if (nome is "homem" or "mulher") Provar(v.AssinaturaDeFrente() != retrato, $"POSES481 {nome} contraprova do retrato no grito");
			CharacterVisual.RetratoGritaDeTeste = false;
			v.PedirEnrage(false);
			v.Free();
		}
		var velho = Boneco481(raca: "Demon", corpo: 3);
		AddChild(velho);
		Provar(velho.FolhaDoCorpoDeTeste == FolhaAntiga481, "POSES481 folha antiga " + velho.FolhaDoCorpoDeTeste);
		velho.SetMotion(Facing.East, false);
		for (int i = 0; i < 4; i++)
		{
			velho.RestartState("attack", .4f, i);
			Provar(velho.AnimacaoDeTeste == "attack_east", $"POSES481 folha antiga: o golpe {i} e o soco dela ({velho.AnimacaoDeTeste})");
		}
		velho.SetPose(Protocol.Pose.Normal);
		velho.Arremessar(Facing.East);
		Provar(velho.RotationDegrees == 90 && velho.AnimacaoDeTeste == "default_east",
			$"POSES481 folha antiga arremessada: {velho.AnimacaoDeTeste} {velho.RotationDegrees}");
		velho.Free();

		await Revisao481();
		await Membros481();
		await SemCima481();
		await Tintas481();
		await Olhos481(new Rgb(40, 200, 90));
		await Olhos481(new Rgb(0, 0, 0));
		CharacterVisual.PretoSemCorDeTeste = true;
		await Olhos481(new Rgb(0, 0, 0), defeito: true);
		CharacterVisual.PretoSemCorDeTeste = false;
		await Aureola481();
		await Rabo481();
		await Prancha481();
	}

	private static void Em481(CharacterVisual v, string pose, Facing dir)
	{
		v.SetMotion(dir, false);
		v.SetState(pose);
		if (pose is "ko") v.DeitarPor(dir);
	}

	// 3. O MEMBRO ARRANCADO some por inteiro e sozinho, o que ele cobria aparece vestido, e a ferida pinta so a regiao dela, em pe, no ar e caido.
	private async Task Membros481()
	{
		string[] poses = ["default", "flight", "ko", "attack", "kick", "lkick", "block"];
		var bits = new[] { MascaraDeFeridas.Membro.BracoEsq, MascaraDeFeridas.Membro.BracoDir, MascaraDeFeridas.Membro.PernaEsq, MascaraDeFeridas.Membro.PernaDir };
		foreach (int defeito in new[] { 0, 1, 2 })
		foreach (bool jovem in new[] { false, true })
		{
			CharacterVisual.MembrosPorFaixaDeTeste = defeito == 1;
			CharacterVisual.MembroAbreBuracoDeTeste = defeito == 2;
			var mesa = new Mesa481(this);
			var lista = new List<(string Pose, Facing Dir, int Caso, int Id, int Quadro)>();
			foreach (string pose in poses)
			foreach (Facing dir in Rumos481)
			for (int caso = -1; caso < 5; caso++)
			{
				var v = Boneco481(jovem: jovem, roupa: true);
				int id = mesa.Por(v);
				Em481(v, pose, dir);
				if (caso is >= 0 and < 4) v.Ferir(new MascaraDeFeridas(0, 0, 0, 0, 0, (byte)bits[caso]), 5);
				if (caso == 4) v.Ferir(new MascaraDeFeridas(0xFF, 0, 0, 0, 0), 5);
				lista.Add((pose, dir, caso, id, Quadro481(v)));
			}
			await mesa.Revelar();
			byte[] mapa = Geracoes480.Membros(jovem).Pontos;
			int erradas = 0;
			foreach (var (pose, dir, caso, id, quadro) in lista)
			{
				if (caso < 0) continue;
				int inteiro = id - caso - 1, sobra = 0, sumiuFora = 0, pintouFora = 0, doMembro = 0, pintados = 0, atras = 0, buracos = 0;
				for (int y = 0; y < 32; y++)
				for (int x = 0; x < 32; x++)
				{
					var a = mesa.Ponto(inteiro, x, y);
					if (a.A == 0) continue;
					var b = mesa.Ponto(id, x, y);
					int k = ((quadro / 16 * 32 + y) * 512 + quadro % 16 * 32 + x) * 3, parte = mapa[k] / 40, dx = mapa[k + 1] - 128, dy = mapa[k + 2] - 128;
					if (caso < 4)
					{
						if (parte == caso + 3 && (dx != 0 || dy != 0)) { atras++; if (b != mesa.Ponto(inteiro, x + dx, y + dy)) buracos++; }
						else if (parte == caso + 3) { doMembro++; if (b.A != 0) sobra++; }
						else if (b.A == 0) sumiuFora++;
						else if (b != a) pintouFora++;
					}
					else if (b != a) { if (parte == 0) pintados++; else pintouFora++; }
				}
				// a migalha que o corte solta some junto (PedacosSoltos)
				bool ok = caso < 4 ? sobra == 0 && pintouFora == 0 && sumiuFora <= 6 && buracos <= (sumiuFora > 0 ? 6 : 0) : pintouFora == 0 && pintados > 12;
				if (!ok) erradas++;
				if (defeito == 0) Provar(ok, $"POSES481 {(jovem ? "jovem" : "adulto")} {pose} {dir} {(caso < 4 ? bits[caso] : "sangue na cabeca")}: membro {doMembro} "
					+ $"sobra {sobra} sumiu fora {sumiuFora} pintou fora {pintouFora} pintou {pintados} atras {atras} buracos {buracos}");
			}
			if (defeito == 1) Provar(erradas > 40, $"POSES481 contraprova da faixa, jovem={jovem}: {erradas} poses erradas");
			if (defeito == 2) Provar(erradas > 10, $"POSES481 contraprova do buraco, jovem={jovem}: {erradas} poses erradas");
			mesa.Fechar();
			await SoltarFiguras481();
		}
		CharacterVisual.MembrosPorFaixaDeTeste = CharacterVisual.MembroAbreBuracoDeTeste = false;
	}

	// 4. A TINTA DE CADA FAMILIA muda os pontos dela, na luz de cada um, e mais nenhum. Todo corpo da ficha que aceita cor.
	private async Task Tintas481()
	{
		var tinta = new Rgb(230, 40, 200);
		var mesa = new Mesa481(this);
		var casos = new List<(PaletaCorpo481.Folha481 Folha, int Casa, int Tom, int Original, int Pintado)>();
		var vistas = new HashSet<string>();
		foreach (string raca in new[] { "Human", "Namekian", "Majin", "Kai", "Demon", "Makyo", "Alien", "Heran", "Yardrat", "SpiritDoll" })
		foreach (bool mulher in new[] { false, true })
		{
			var corpos = _cat.CorposDe(raca).Para(mulher ? "Female" : "Male");
			for (int i = 0; i < corpos.Count; i++)
			{
				if (PaletaCorpo481.Da(corpos[i]) is not { } folha || !vistas.Add(folha.Id)) continue;
				// o verde claro do Namekuseijin (tom 0) clareia a folha inteira: pintar uma familia nao pode mexer nas outras nem nele
				foreach (int tom in raca == "Namekian" ? new[] { 1, 0 } : [1])
				{
					int original = mesa.Por(Boneco481(mulher, false, raca, i, ajuste: ap => ap.Tom = tom));
					for (int casa = 0; casa < PaletaCorpo481.Casas; casa++)
					{
						if (!folha.Pinta(casa)) continue;
						int c = casa;
						casos.Add((folha, casa, tom, original, mesa.Por(Boneco481(mulher, false, raca, i, ajuste: ap =>
							{ ap.Tom = tom; ap.PintarCorpo481(c, tinta); }))));
					}
				}
			}
		}
		await mesa.Revelar();
		foreach (var (folha, casa, tomDoCorpo, original, pintado) in casos)
		{
			var png = ResourceLoader.Load<Image>(PaletaCorpo481.Pasta + folha.Png + ".png");
			byte[] la = png.GetData();
			var tons = folha.Tons.ToDictionary(t => t.Cinza);
			int certos = 0, fora = 0, torta = 0;
			for (int y = 0; y < 32; y++)
			for (int x = 0; x < 32; x++)
			{
				int k = (y * png.GetWidth() + x) * 2;
				if (la[k + 1] == 0) continue;
				var tom = tons[la[k]];
				var a = mesa.Ponto(original, x, y);
				var b = mesa.Ponto(pintado, x, y);
				if (tom.Casa != casa) { if (b != a) fora++; continue; }
				int Certo(int c) => tom.Luz <= 192 ? c * tom.Luz / 192 : c + (255 - c) * (tom.Luz - 192) / 209;
				if (Math.Abs(b.R - Certo(tinta.R)) <= 3 && Math.Abs(b.G - Certo(tinta.G)) <= 3 && Math.Abs(b.B - Certo(tinta.B)) <= 3) certos++;
				else if (tomDoCorpo == 1) torta++;
			}
			Provar(certos > 0 && fora == 0 && torta == 0, $"POSES481 tinta {folha.Id} {folha.Familias[casa]}: {certos} certos, {fora} fora, {torta} tortos");
		}
		Provar(vistas.Count >= 30 && casos.Count >= 60, $"POSES481 {vistas.Count} folhas, {casos.Count} familias pintadas");
		mesa.Fechar();
		await SoltarFiguras481();
	}

	// (2026-12-23) A COR DO OLHO SAI EXATA em todo corpo de iris propria. A camada soma a cor escolhida ao desenho dela, e a iris azul da mulher
	// misturava: o verde do Super Saiyajin saia azul e o dourado do Super Saiyajin 4, rosa.
	// (2026-12-23) E O PRETO TAMBEM: a tinta zerada era lida como "sem cor", e a mulher que escolhia olho preto ficava com o azul do desenho.
	private async Task Olhos481(Rgb cor, bool defeito = false)
	{
		int azuis = 0;
		var mesa = new Mesa481(this);
		var casos = new List<(PaletaCorpo481.Folha481 Folha, int Original, int Pintado)>();
		var vistas = new HashSet<string>();
		foreach (bool jovem in new[] { false, true })
		foreach (string raca in new[] { "Human", "Namekian", "Majin", "Kai", "Demon", "Makyo", "Alien", "Heran", "Yardrat", "SpiritDoll" })
		foreach (bool mulher in new[] { false, true })
		{
			var corpos = _cat.CorposDe(raca).Para(mulher ? "Female" : "Male");
			for (int i = 0; i < corpos.Count; i++)
			{
				if (PaletaCorpo481.Da(corpos[i], jovem) is not { } folha || !Array.Exists(folha.Tons, t => t.Casa == PaletaCorpo481.Iris)
					|| !vistas.Add(folha.Id)) continue;
				casos.Add((folha, mesa.Por(Boneco481(mulher, jovem, raca, i)), mesa.Por(Boneco481(mulher, jovem, raca, i, ajuste: ap => ap.CorOlho = cor))));
			}
		}
		await mesa.Revelar();
		foreach (var (folha, original, pintado) in casos)
		{
			var png = ResourceLoader.Load<Image>(PaletaCorpo481.Pasta + folha.Png + ".png");
			byte[] la = png.GetData();
			var iris = folha.Tons.Where(t => t.Casa == PaletaCorpo481.Iris).Select(t => t.Cinza).ToHashSet();
			int certos = 0, errados = 0, fora = 0;
			for (int y = 0; y < 32; y++)
			for (int x = 0; x < 32; x++)
			{
				int k = (y * png.GetWidth() + x) * 2;
				var b = mesa.Ponto(pintado, x, y);
				if (la[k + 1] == 0 || !iris.Contains(la[k])) { if (b != mesa.Ponto(original, x, y)) fora++; }
				else if (Math.Abs(b.R - cor.R) <= 2 && Math.Abs(b.G - cor.G) <= 2 && Math.Abs(b.B - cor.B) <= 2) certos++;
				else errados++;
			}
			if (defeito) { if (errados > 0) azuis++; }
			else Provar(certos > 0 && errados == 0 && fora == 0,
				$"POSES481 olho {folha.Id} {cor}: {certos} pontos na cor escolhida, {errados} em outra cor, {fora} fora da iris");
		}
		if (defeito) Provar(azuis > 5, $"POSES481 contraprova do olho preto: {azuis} corpos com o olho do desenho");
		Provar(casos.Count >= 40, $"POSES481 {casos.Count} corpos de olho pintado");
		mesa.Fechar();
		await SoltarFiguras481();
	}

	// (2026-12-23) A AUREOLA DO MORTO acompanha a cabeca do corpo novo em toda pose, um a tres pontos acima dela. A folha antiga tem um desenho so por
	// lado e fica onde a cabeca antiga estava: e a contraprova.
	private async Task Aureola481()
	{
		string[] poses = ["default", "walk", "flight", "ko", "attack", "lpunch", "kick", "lkick", "block", "powerup", "meditate", "blast"];
		foreach (bool defeito in new[] { false, true })
		{
			CharacterVisual.AureolaAntigaDeTeste = defeito;
			int medidas = 0;
			var fora = new List<string>();
			foreach (var (mulher, jovem) in new[] { (false, false), (true, false), (false, true), (true, true) })
			{
				var v = Boneco481(mulher, jovem);
				AddChild(v);
				v.MostrarAureola(true);
				var corpo = ResourceLoader.Load<Image>(PaletaCorpo481.Pasta + PaletaCorpo481.Da(v.FolhaDoCorpoDeTeste, jovem)!.Png + ".png");
				byte[] mapa = Geracoes480.Membros(jovem).Pontos;
				foreach (string pose in poses)
				foreach (Facing dir in Rumos481)
				{
					Em481(v, pose, dir);
					int quadro = Quadro481(v), x0 = 32, x1 = -1, topo = 32;
					for (int y = 0; y < 32; y++)
					for (int x = 0; x < 32; x++)
					{
						int px = quadro % 16 * 32 + x, py = quadro / 16 * 32 + y;
						if (corpo.GetPixel(px, py).A == 0 || mapa[(py * 512 + px) * 3] / 40 != 0) continue;
						(x0, x1, topo) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(topo, y));
					}
					medidas++;
					Rect2 anel = v.CaixaDaAureolaDeTeste ?? default;
					float lado = anel.GetCenter().X + 16 - (x0 + x1 + 1) / 2f, acima = topo - (anel.End.Y + 16 - 1);
					if (Math.Abs(lado) > 1.5f || acima is < 1 or > 3) fora.Add($"{(jovem ? "jovem" : "adulto")} {v.AnimacaoDeTeste} lado {lado:0.0} acima {acima:0}");
				}
				v.Free();
				await SoltarFiguras481();
			}
			Provar(defeito ? fora.Count > 60 : fora.Count == 0,
				$"POSES481 {(defeito ? "contraprova da aureola antiga" : "a aureola segue a cabeca")}: {fora.Count} fora em {medidas}; "
				+ string.Join("; ", fora.Take(3)));
		}
		CharacterVisual.AureolaAntigaDeTeste = false;
	}

	// (2026-12-23) O RABO DO BILLS nasce por cima da roupa quando ele esta de costas, em toda pose de pe e no voo; caido, ele sai por tras da perna e so
	// tem de aparecer do lado. A mesma peca no jogador continua inteira.
	private async Task Rabo481()
	{
		const string traje = "res://Assets/Sprites/Clothes/Armor/Beerus Inspired Suit (DU).tres", raca = Jandirus.Core.Npc.BillsEWhis.RacaDoBills;
		var paleta = PaletaCorpo481.Da(Jandirus.Core.Npc.BillsEWhis.FolhaDoCorpo(raca)!)!;
		byte[] la = ResourceLoader.Load<Image>(PaletaCorpo481.Pasta + paleta.Png + ".png").GetData();
		string[] poses = ["default", "walk", "flight", "ko", "attack", "lpunch", "kick", "lkick", "block", "powerup", "blast"];
		foreach (bool defeito in new[] { false, true })
		{
			Geracoes480.RoupaPorCimaDoRaboDeTeste = defeito;
			var mesa = new Mesa481(this);
			var casos = new List<(string Pose, Facing Dir, int Nu, int Vestido, int Quadro)>();
			byte[] mapa = [];
			foreach (string pose in poses)
			foreach (Facing dir in Rumos481)
			{
				CharacterVisual nu = Boneco481(raca: raca), vestido = Boneco481(raca: raca, ajuste: ap => ap.Roupa.Add(new PecaDeRoupa(traje)));
				int a = mesa.Por(nu), b = mesa.Por(vestido);
				Em481(nu, pose, dir);
				Em481(vestido, pose, dir);
				casos.Add((pose, dir, a, b, Quadro481(vestido)));
				mapa = Geracoes480.Membros(false, nu.FolhaDoCorpo).Pontos;
			}
			await mesa.Revelar();
			int tapados = 0, livres = 0, cobertos = 0;
			foreach (var (pose, dir, nu, vestido, quadro) in casos)
			{
				int daPose = 0, aoLado = 0;
				for (int y = 0; y < 32; y++)
				for (int x = 0; x < 32; x++)
				{
					int k = ((quadro / 16 * 32 + y) * 512 + quadro % 16 * 32 + x) * 2;
					bool igual = mesa.Ponto(nu, x, y) == mesa.Ponto(vestido, x, y);
					if (igual && la[k + 1] > 0 && mapa[k / 2 * 3] == 0 && mapa[k / 2 * 3 + 1] == 0) aoLado++;
					if (la[k + 1] > 0 && Array.IndexOf(paleta.Frente, la[k]) >= 0) { daPose++; if (igual) livres++; else tapados++; }
					else if (!igual) cobertos++;
				}
				if (!defeito && dir == Facing.North) Provar(pose == "ko" ? daPose == 0 && aoLado > 25 : daPose > 10,
					$"POSES481 o rabo do Bills de costas em {pose}: {daPose} pontos na frente, {aoLado} a vista");
			}
			Provar(cobertos > 2000 && (defeito ? tapados > 100 : tapados == 0 && livres > 300),
				$"POSES481 {(defeito ? "contraprova: a roupa tapa o rabo do Bills" : "o rabo do Bills por cima da roupa")}: {livres} livres, {tapados} tapados, "
				+ $"{cobertos} de roupa");
			mesa.Fechar();
			await SoltarFiguras481();
		}
		Geracoes480.RoupaPorCimaDoRaboDeTeste = false;
		var jogador = Boneco481(ajuste: ap => ap.Roupa.Add(new PecaDeRoupa(traje)));
		AddChild(jogador);
		var camada = jogador.CamadasDeTeste().First(c => c.Sprite.GetMeta("src", "").AsString() == traje).Sprite;
		Provar(camada.GetMeta("frente481", "x").AsString() == "", "POSES481 a roupa do Deus da Destruicao fica inteira no jogador");
		jogador.Free();
	}

	// 5. A prancha pro olho: golpes, C, guarda, furia, arremesso, nocaute e os membros.
	private async Task Prancha481()
	{
		const int h = 1500;
		var tela = Tela(h);
		try
		{
			Topo(tela, "Poses de luta", "Soco e chute ao acaso, C, guarda, fúria, arremesso, nocaute e membros perdidos.", "GENERATIONS    /    481");
			int linha = 0;
			void Fila(string titulo, params (string Nome, Action<CharacterVisual> Pose)[] celulas)
			{
				Texto(tela, 34, 92 + linha * 172, 800, titulo, 17, Ouro, true);
				for (int i = 0; i < celulas.Length; i++)
				{
					int x = 24 + i * 154, y = 124 + linha * 172;
					Caixa(tela, x, y, 148, 134, i % 2 == 0 ? "516f88" : "455f79");
					var v = Vestir(tela, linha == 6 ? Mulher : linha % 2 == 0 ? Homem : linha == 5 ? Jovem : Guerreiro, x + 74, y + 66, 4);
					celulas[i].Pose(v);
					Texto(tela, x, y + 104, 148, celulas[i].Nome, 14, Claro);
				}
				linha++;
			}
			(string, Action<CharacterVisual>) Golpe(string nome, int golpe, Facing dir) => (nome, v =>
			{
				v.SetMotion(dir, false);
				v.RestartState("attack", .4f, golpe);
				var s = Corpo481(v);
				v.QuadroDoCorpoPresoDeTeste = Math.Max(0, s.SpriteFrames.GetFrameCount(s.Animation) - 1);
				v._Process(0);
			});
			(string, Action<CharacterVisual>) Fixa(string nome, string pose, Facing dir, int amp = 0) => (nome, v =>
			{
				Em481(v, pose, dir);
				if (amp != 0) v.Ferir(new MascaraDeFeridas(0x40, 0x60, 0, 0, 0, (byte)amp), 5);
			});
			string[] nomes = ["Soco", "Soco esq.", "Chute", "Chute esq."];
			Fila("Ataque de lado e de frente", [.. nomes.Select((n, i) => Golpe(n, i, Facing.East)), .. nomes.Select((n, i) => Golpe(n, i, Facing.South))]);
			Fila("Tecla C e guarda", [.. Rumos481.Select(d => Fixa("C", "powerup", d)), .. Rumos481.Select(d => Fixa("Guarda", "block", d))]);
			Fila("Arremesso (voo) e nocaute", [.. Rumos481.Select(d => Fixa("Arremesso", "flight", d)), .. Rumos481.Select(d => Fixa("Nocaute", "ko", d))]);
			Fila("Sem o braço esquerdo", [.. Rumos481.Select(d => Fixa("De pé", "default", d, 1)), .. Rumos481.Select(d => Fixa("Caído", "ko", d, 1))]);
			Fila("Sem a perna direita", [.. Rumos481.Select(d => Fixa("De pé", "default", d, 8)), .. Rumos481.Select(d => Fixa("Caído", "ko", d, 8))]);
			Fila("Jovem sem o braço direito", [.. Rumos481.Select(d => Fixa("No ar", "flight", d, 2)), .. Rumos481.Select(d => Fixa("Caído", "ko", d, 2))]);
			Fila("Mulher sem a perna esquerda", [.. Rumos481.Select(d => Fixa("No ar", "flight", d, 4)), .. Rumos481.Select(d => Fixa("Fúria", "superform", d, 4))]);
			await Salvar(tela, "481-poses", true, h);
		}
		finally { tela.Free(); }
	}
}
#endif
