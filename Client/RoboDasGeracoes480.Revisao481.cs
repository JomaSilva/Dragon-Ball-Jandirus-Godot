#if DEBUG
using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Combat;
using Jandirus.Core.Races;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

// (2026-12-23, o pedido 481) O que a revisao do codigo achou e as outras provas nao viam. Cada familia roda com o defeito ligado e com ele
// desligado, na mesma conta.
public partial class RoboDasGeracoes480
{
	private async Task Revisao481()
	{
		CargaNoArremesso481();
		GuardaAntiga481();
		VoltaDoMajin481();
		LuzNoPedido481();
		await OlhoDoBio481();
		await MembrosDoCellJr481();
		MapaDasCaudas481();
		await Caudas481();
	}

	// Quem e arremessado com o C preso voa no quadro de voo, olhando pra qualquer lado (atingido pelas costas o olhar ja e o do voo), e volta a
	// carregar no pouso. Defeito 1: a carga ganha do voo. Defeito 2: a pose so muda quando o olhar muda.
	private void CargaNoArremesso481()
	{
		for (int defeito = 0; defeito < 3; defeito++)
		{
			CharacterVisual.CargaNoArremessoDeTeste = defeito;
			int voos = 0, voltas = 0;
			var v = Boneco481();
			AddChild(v);
			foreach (var pose in new[] { Protocol.Pose.Normal, Protocol.Pose.Voando })
			foreach (Facing dir in Rumos481)
			foreach (Facing olhar in Rumos481)
			{
				v.SetPose(pose);
				v.SetMotion(olhar, false);
				v.Reunindo = true;
				v.Arremessar(dir);
				if (v.AnimacaoDeTeste == "flight_" + MoveRules.FacingSuffix(dir)) voos++;
				v.SetPose(pose);             // o pouso na ordem do RemotePlayer: a pose primeiro, o rumo depois
				v.GirarPara(Vec2.Zero);
				if (v.AnimacaoDeTeste == "powerup_" + MoveRules.FacingSuffix(olhar)) voltas++;
				v.Reunindo = false;
			}
			v.Free();
			Provar(defeito switch { 0 => voos == 32 && voltas == 32, 1 => voos == 0, _ => voos < 32 || voltas < 32 },
				$"REVISAO481 arremessado com o C preso, defeito {defeito}: {voos} voos e {voltas} voltas em 32");
		}
		CharacterVisual.CargaNoArremessoDeTeste = 0;
	}

	// A folha antiga nao tem guarda desenhada: quem anda defendendo mexe as pernas, e quem voa usa o voo dela.
	private void GuardaAntiga481()
	{
		foreach (bool defeito in new[] { false, true })
		{
			CharacterVisual.GuardaPresaDeTeste = defeito;
			var v = Boneco481(raca: "Demon", corpo: 3);
			AddChild(v);
			v.SetPose(Protocol.Pose.Bloqueando);
			v.SetMotion(Facing.East, true);
			var quadros = new HashSet<int>();
			for (int i = 0; i < 40; i++) { v._Process(0.05); quadros.Add(v.QuadroDeTeste481); }
			string andando = v.AnimacaoDeTeste;
			v.EmVoo = true;
			string noAr = v.AnimacaoDeTeste;
			v.Free();
			Provar(defeito ? quadros.Count == 1 : quadros.Count > 2 && andando == "walk_east" && noAr.StartsWith("flight"),
				$"REVISAO481 folha antiga na guarda, defeito {defeito}: {quadros.Count} quadros em {andando}, no ar {noAr}");
		}
		CharacterVisual.GuardaPresaDeTeste = false;
	}

	// Todo Majin da criacao se refaz dos pedacos com o proprio corpo, o Kid Boo tambem.
	private void VoltaDoMajin481()
	{
		foreach (bool defeito in new[] { false, true })
		{
			PedacosDoMajin.SoDaPastaMajinsDeTeste = defeito;
			var outros = new List<string>();
			int vistos = 0;
			foreach (bool mulher in new[] { false, true })
				for (int i = 0; i < _cat.CorposDe("Majin").Para(mulher ? "Female" : "Male").Count; i++)
				{
					var v = Boneco481(mulher, false, "Majin", i);
					var volta = PedacosDoMajin.FolhaDaReconstrucao(v.FolhaDoCorpo);
					vistos++;
					if (volta?.HasAnimation(PedacosDoMajin.AnimDaReconstrucao) != true || volta.ResourcePath != v.FolhaDoCorpoDeTeste)
						outros.Add($"{v.FolhaDoCorpoDeTeste.GetFile()} -> {volta?.ResourcePath.GetFile()}");
					v.Free();
				}
			Provar(vistos == 5 && (defeito ? outros.Count == 1 : outros.Count == 0),
				$"REVISAO481 a volta dos pedacos em {vistos} Majins, defeito {defeito}: {string.Join(", ", outros)}");
		}
		PedacosDoMajin.SoDaPastaMajinsDeTeste = false;
	}

	// Quem tem cor de cabelo escolhida chega com a luz do corte pedida; quem nao usa o mapa nao gasta o lugar dele.
	private void LuzNoPedido481()
	{
		foreach (var (caso, defeito) in new[] { ("escolhida", true), ("escolhida", false), ("sem cor", false), ("grisalho", false) })
		{
			var ap = new Appearance { CorCabelo = caso == "sem cor" ? null : new Rgb(40, 90, 200), CabeloDeVelho = caso == "grisalho" };
			string corte = "";
			foreach (var c in _cat.Cabelos)
			{
				if (c.Sprite is not { } sprite) continue;
				string novo = Cabelos480.Encaixar(sprite, true, false);
				if (Cabelos480.CorDaArte(novo) == null || Geracoes480.PedidaDeTeste("luz " + novo)) continue;
				(ap.Cabelo, corte) = (c.Nome, novo);
				break;
			}
			Geracoes480.MapaForaDoPedidoDeTeste = defeito;
			CharacterVisual.Adiantar(_cat, ap, "Human", "Male");
			Geracoes480.MapaForaDoPedidoDeTeste = false;
			bool pedida = Geracoes480.PedidaDeTeste("luz " + corte);
			Provar(corte.Length > 0 && pedida == (caso == "escolhida" && !defeito),
				$"REVISAO481 luz do cabelo no pedido, {caso}, defeito {defeito}: {pedida}, {corte.GetFile()}");
		}
	}

	// A cor "Olhos" da paleta do Bio-Androide pinta a iris das cinco formas novas, no tom exato.
	private async Task OlhoDoBio481()
	{
		var cor = new Rgb(40, 200, 90);
		foreach (bool defeito in new[] { false, true })
		{
			Geracoes480.OlhoDoBioSemMapaDeTeste = defeito;
			var mesa = new Mesa481(this);
			var casos = new List<(string Id, int Original, int Pintado)>();
			for (int forma = 1; forma <= 5; forma++)
			{
				int f = forma;
				string id = "A" + (138 + f);
				int Por(Action<Appearance>? ajuste)
				{
					var v = Boneco481(raca: BioAndroids.Raca, corpo: Math.Min(f, 3), ajuste: ajuste);
					int lugar = mesa.Por(v);
					if (f > 3) MudarForma480(v, f == 4 ? "golden_perfect" : "bio_max");
					v.SetMotion(Facing.South, false);
					return lugar;
				}
				casos.Add((id, Por(null), Por(ap => ap.PintarBio448(f, PaletaCorpo481.OlhosDoBio(id), cor))));
			}
			await mesa.Revelar();
			foreach (var (id, original, pintado) in casos)
			{
				var folha = PaletaCorpo481.DoId(id)!;
				var png = ResourceLoader.Load<Image>(PaletaCorpo481.Pasta + folha.Png + ".png");
				byte[] la = png.GetData();
				var tons = folha.Tons.ToDictionary(t => t.Cinza);
				int certos = 0, errados = 0, fora = 0;
				for (int y = 0; y < 32; y++)
				for (int x = 0; x < 32; x++)
				{
					int k = (y * png.GetWidth() + x) * 2;
					if (la[k + 1] == 0) continue;
					var tom = tons[la[k]];
					var b = mesa.Ponto(pintado, x, y);
					if (tom.Casa != PaletaCorpo481.Iris) { if (tom.Casa != PaletaCorpo481.OlhosDoBio(id) && b != mesa.Ponto(original, x, y)) fora++; }
					else if (Math.Abs(b.R - cor.R) <= 2 && Math.Abs(b.G - cor.G) <= 2 && Math.Abs(b.B - cor.B) <= 2) certos++;
					else errados++;
				}
				Provar(defeito ? certos == 0 : certos > 0 && errados == 0 && fora == 0,
					$"REVISAO481 cor dos olhos do Bio {id}, defeito {defeito}: {certos} na cor escolhida, {errados} em outra, {fora} fora do olho");
			}
			mesa.Fechar();
			await SoltarFiguras481();
		}
		Geracoes480.OlhoDoBioSemMapaDeTeste = false;
	}

	// O Cell Jr tem o tamanho do jovem: perder um membro nao pode levar o rosto junto.
	private async Task MembrosDoCellJr481()
	{
		var bits = new[] { MascaraDeFeridas.Membro.BracoEsq, MascaraDeFeridas.Membro.BracoDir, MascaraDeFeridas.Membro.PernaEsq, MascaraDeFeridas.Membro.PernaDir };
		byte[] mapa = Geracoes480.Membros(true).Pontos;
		foreach (bool defeito in new[] { false, true })
		{
			Geracoes480.VilaoSemNumeroDeTeste = defeito;
			var mesa = new Mesa481(this);
			var lista = new List<(string Nome, int Caso, int Id, int Quadro)>();
			string folha = "";
			foreach (string pose in new[] { "default", "block", "flight" })
			foreach (Facing dir in Rumos481)
			for (int caso = -1; caso < 4; caso++)
			{
				var v = Boneco481(raca: BioAndroids.Raca, corpo: Jandirus.Core.Npc.TorneioDoCell.CorpoDoCellJr);
				folha = v.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
				int id = mesa.Por(v);
				Em481(v, pose, dir);
				if (caso >= 0) v.Ferir(new MascaraDeFeridas(0, 0, 0, 0, 0, (byte)bits[caso]), 5);
				lista.Add((pose + " " + dir, caso, id, Quadro481(v)));
			}
			await mesa.Revelar();
			int rosto = 0, membro = 0;
			foreach (var (_, caso, id, quadro) in lista)
				for (int y = 0; caso >= 0 && y < 32; y++)
				for (int x = 0; x < 32; x++)
				{
					var a = mesa.Ponto(id - caso - 1, x, y);
					if (a.A == 0 || mesa.Ponto(id, x, y) == a) continue;
					int parte = mapa[((quadro / 16 * 32 + y) * 512 + quadro % 16 * 32 + x) * 3] / 40;
					if (parte == 0) rosto++; else if (parte == caso + 3) membro++;
				}
			mesa.Fechar();
			await SoltarFiguras481();
			Provar(folha == "V304" && membro > 200 && (defeito ? rosto > 20 : rosto <= 4),
				$"REVISAO481 Cell Jr sem um membro, defeito {defeito}: {folha}, {membro} pontos do membro e {rosto} do rosto mudaram");
		}
		Geracoes480.VilaoSemNumeroDeTeste = false;
	}

	// (2026-12-23) O MAPA DO RABO POR INTEIRO, em todo quadro que o jogo toca: onde o rabo aparece ha marca; o mesmo desenho, parado, andado ou
	// espelhado, tem a mesma marca; e nao sobra ponto de braco cercado de rabo (os furos que se viam sem o braco). Defeito 1: o mapa do corpo de gente.
	// Defeito 2: um quadro so, com um furo em cada tres pontos.
	private void MapaDasCaudas481()
	{
		// a folha e os quadros em que o corpo tapa o rabo
		(string Folha, int[] Tapado)[] folhas =
		[
			("A88", []), ("A90", []), ("A92", [24, 25, 72]), ("A60", [24, 25, 72]), ("A144", [24, 25, 72]), ("A130", []), ("A139", []),
			("A140", [0, 4, 5, 6, 7, 21, 24, 25, 72, 80, 84, 93, 97, 101, 102, 109, 110, 117, 118, 125, 126, 133]),
		];
		int[] joga = [.. Enumerable.Range(0, 60), .. Enumerable.Range(72, 4), .. Enumerable.Range(80, 5), .. Enumerable.Range(93, 44)];
		foreach (int defeito in new[] { 1, 2, 0 })
		{
			int semMarca = 0, diferentes = 0, furos = 0, marcados = 0;
			var onde = new List<string>();
			foreach (var (folha, tapado) in folhas)
			{
				if (PaletaCorpo481.DoId(folha) is not { } f) { Provar(false, "REVISAO481 sem a folha " + folha); return; }
				byte[] cor = Geracoes480.Cinza("Corpos/" + f.Png).Dados;
				var dela = new SpriteFrames();
				dela.SetMeta("g480", folha);
				byte[] mapa = Geracoes480.Membros(false, defeito == 1 ? null : dela).Pontos;
				var vistos = new Dictionary<string, string>();
				foreach (int t in joga)
				{
					int Ponto(int x, int y) => (t / 16 * 32 + y) * 512 + t % 16 * 32 + x;
					bool Cheio(int x, int y) => x is >= 0 and < 32 && y is >= 0 and < 32 && cor[Ponto(x, y) * 2 + 1] != 0;
					bool Rabo(int x, int y) => Cheio(x, y) && mapa[Ponto(x, y) * 3] == 0 && mapa[Ponto(x, y) * 3 + 1] == 0
						&& (defeito != 2 || t != 2 || (x + y) % 3 != 0);
					int x0 = 32, x1 = -1, y0 = 32, y1 = -1, rabo = 0, furo = 0;
					for (int y = 0; y < 32; y++)
					for (int x = 0; x < 32; x++)
					{
						if (!Cheio(x, y)) continue;
						(x0, x1, y0, y1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y));
						if (Rabo(x, y)) { rabo++; continue; }
						if (mapa[Ponto(x, y) * 3] / 40 < 3 && !(defeito == 2 && t == 2)) continue;
						int perto = 0;
						for (int d = 0; d < 9; d++) if (d != 4 && Rabo(x + d % 3 - 1, y + d / 3 - 1)) perto++;
						if (perto >= 5) furo++;
					}
					marcados += rabo;
					furos = Math.Max(furos, furo);
					if ((rabo == 0) != tapado.Contains(t)) { semMarca++; onde.Add(folha + ":" + t); }
					string Le(bool espelho, bool marca)
					{
						var s = new System.Text.StringBuilder();
						for (int y = y0; y <= y1; y++)
						for (int i = 0; i <= x1 - x0; i++)
						{
							int x = espelho ? x1 - i : x0 + i;
							s.Append(marca ? (Rabo(x, y) ? '1' : '0') : (char)(Cheio(x, y) ? cor[Ponto(x, y) * 2] + 1 : 0));
						}
						return s.Append(':').Append(x1 - x0).ToString();
					}
					string um = Le(false, false), outro = Le(true, false);
					bool vira = string.CompareOrdinal(outro, um) < 0;
					string marca = Le(vira, true);
					if (!vistos.TryAdd(vira ? outro : um, marca) && vistos[vira ? outro : um] != marca) { diferentes++; onde.Add(folha + "=" + t); }
				}
			}
			bool certo = semMarca == 0 && diferentes == 0 && furos <= 8 && marcados > 50000;
			Provar(defeito switch { 0 => certo, 1 => semMarca > 700, _ => diferentes > 0 && furos > 8 },
				$"REVISAO481 o mapa do rabo, defeito {defeito}: {semMarca} quadros sem marca, {diferentes} desenhos iguais com marca diferente, no pior quadro {furos} "
				+ $"pontos de membro cercados, {marcados} marcas {string.Join(' ', onde.Take(8))}");
		}
	}

	// (2026-12-23) O RABO E A ASA desenhados na folha do corpo nao sao braco nem perna: sem um membro eles ficam inteiros, e nada sobra solto no ar.
	// Com o defeito ligado volta o mapa do corpo de gente, que dava cada ponto deles ao membro mais perto.
	private async Task Caudas481()
	{
		(string Folha, string Raca, int Corpo, string Frost)[] corpos =
		[
			("A88", "Frost Demon", 0, "Changling - Form 1"), ("A90", "Frost Demon", 0, "Changling - Form 2"), ("A92", "Frost Demon", 0, "Changling - Form 3"),
			("A60", "Frost Demon", 0, "Changeling Form 4"), ("A144", "Frost Demon", 0, "GoldIcer"), ("A130", "Demon", 111, ""),
			("A139", BioAndroids.Raca, 1, ""), ("A140", BioAndroids.Raca, 2, ""),
		];
		(string Pose, Facing Dir)[] poses =
		[
			("default", Facing.South), ("default", Facing.North), ("default", Facing.East), ("default", Facing.West),
			("flight", Facing.East), ("attack", Facing.South), ("kick", Facing.East), ("ko", Facing.East),
		];
		foreach (bool defeito in new[] { true, false })
		{
			var contas = new List<string>();
			int soltos = 0, faltou = 0;
			foreach (var c in corpos)
			{
				var mesa = new Mesa481(this);
				var quadros = new List<int>();
				byte[] mapa = [];
				string folha = "";
				foreach (var (pose, dir) in poses)
				for (int caso = 0; caso < 5; caso++)
				{
					Geracoes480.RaboCaiComOMembroDeTeste = false;
					var v = Boneco481(raca: c.Raca, corpo: c.Corpo, ajuste: ap =>
					{
						if (c.Frost.Length == 0) return;
						ap.FormasDeFrost = [c.Frost];
						ap.Freeza480 = c.Frost != "GoldIcer";
					});
					folha = v.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
					mapa = Geracoes480.Membros(false, v.FolhaDoCorpo).Pontos;
					Geracoes480.RaboCaiComOMembroDeTeste = defeito;
					mesa.Por(v);
					Em481(v, pose, dir);
					if (caso > 0) v.Ferir(new MascaraDeFeridas(0, 0, 0, 0, 0, (byte)(1 << (caso - 1))), 5);
					quadros.Add(Quadro481(v));
				}
				await mesa.Revelar();
				int solto = 0, semRabo = 0, membro = 0, rabo = 0;
				for (int id = 0; id < quadros.Count; id++)
				{
					int inteiro = id / 5 * 5;
					if (id == inteiro) continue;
					solto += Math.Max(0, Solto481(mesa, id) - Solto481(mesa, inteiro));
					for (int i = 0; i < 1024; i++)
					{
						int k = ((quadros[id] / 16 * 32 + i / 32) * 512 + quadros[id] % 16 * 32 + i % 32) * 3;
						if (mesa.Ponto(inteiro, i % 32, i / 32).A == 0) continue;
						bool some = mesa.Ponto(id, i % 32, i / 32).A == 0;
						if (mapa[k + 1] == 0) { rabo++; if (some) semRabo++; }
						else if (some) membro++;
					}
				}
				mesa.Fechar();
				await SoltarFiguras481();
				(soltos, faltou) = (soltos + solto, faltou + semRabo);
				contas.Add($"{folha} solto {solto} rabo {rabo - semRabo}/{rabo} membro {membro}");
				// a migalha do rabo que so se ligava ao corpo pelo membro cai junto com ele (um ponto em cada duzentos, no maximo)
				if (!defeito) Provar(folha == c.Folha && solto == 0 && semRabo * 200 <= rabo && rabo > 200 && membro > 200,
					"REVISAO481 o rabo sem um membro: " + contas[^1]);
			}
			if (defeito) Provar(soltos > 200 && faltou > 1000, $"REVISAO481 CONTRAPROVA o rabo no mapa de gente: {string.Join("; ", contas)}");
		}
		Geracoes480.RaboCaiComOMembroDeTeste = false;
	}

	/// <summary>Quantos pontos deste boneco ficam fora do pedaco maior do desenho (vizinhanca de oito).</summary>
	private static int Solto481(Mesa481 mesa, int id)
	{
		var livre = new HashSet<int>(Enumerable.Range(0, 1024).Where(i => mesa.Ponto(id, i % 32, i / 32).A > 127));
		int todos = livre.Count, maior = 0;
		var fila = new Queue<int>();
		while (livre.Count > 0)
		{
			int tem = 0, primeiro = livre.First();
			livre.Remove(primeiro);
			for (fila.Enqueue(primeiro); fila.TryDequeue(out int i); tem++)
				for (int d = 0; d < 9; d++)
				{
					int x = i % 32 + d % 3 - 1, y = i / 32 + d / 3 - 1;
					if (x >= 0 && y >= 0 && x < 32 && y < 32 && livre.Remove(y * 32 + x)) fila.Enqueue(y * 32 + x);
				}
			maior = Math.Max(maior, tem);
		}
		return todos - maior;
	}
}
#endif
