#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-23, o pedido 481) A Androide 18, o Pui Pui, o Whis e o Bills de FOLHA PROPRIA, na base nova -- o dono, dos quatro montados com o corpo de gente:
// *"faz igual vc fez antes criando um srpite exclusivo pra eles"*; e da 18, com as fotos na mao: *"coloque essa cabelo q to enviando agora, nessa 18"*.
// Nascem pela porta dos NPCs e sao cobrados na tela: a ficha que chegou, as camadas, a luta, a queda, a ferida e o cadaver. A prancha de quadros e
// desenhada pelo jogo com a ficha que veio da rede. `--so-quatro481` roda so esta parte.
internal partial class RoboDasTelas481
{
	/// <summary>O que se espera de cada um, escrito a mao: um engano no `npcs.json` ou na tabela das folhas aparece.</summary>
	private sealed record Proprio481(string Molde, string Raca, string Genero, string Folha, string Cabelo, string Traje);

	private static readonly Proprio481[] Quatro481 =
	[
		new("androide_18", "Human", "Female", "V201", "Android 18 FFDE78", ""), new("pui_pui", "Alien", "Male", "V203", "", ""),
		new("whis", "Anjo", "Male", "V205", "", ""), new("bills", "Hakaishin", "Male", "V204", "", BillsEWhis.Traje),
	];
	private static readonly string[] Moldes481 = [.. Quatro481.Select(q => q.Molde)];

	private int[] Nascer481(GameServer srv, int eu, double passo = 2.2) =>
		[.. Moldes481.Select((m, i) => srv.Palco481_Npc(eu, m, Em(1.2 + i * passo), Facing.South))];

	/// <summary>O que este corpo tem de diferente do esperado, na ficha que a tela recebeu e nas camadas desenhadas. Vazio = nada.</summary>
	private static string OQueFalta481(int k, int id)
	{
		if (World.Instancia?.LookDeTeste(id) is not { } l || Boneco(id) is not { } b) return "sem corpo na tela";
		Proprio481 q = Quatro481[k];
		var falta = new List<string>();
		void Cobra(string oQue, string veio, string quer) { if (veio != quer) falta.Add($"{oQue} [{veio}] em vez de [{quer}]"); }
		Cobra("ficha", l.Raca + " " + l.Genero, q.Raca + " " + q.Genero);
		Cobra("folha", Folha(id), q.Folha);
		Cobra("cabelo", b.TemCabeloVisivelDeTeste ? l.Ap.Cabelo + (l.Ap.CorCabelo is { } c ? $" {c.R:X2}{c.G:X2}{c.B:X2}" : "") : "", q.Cabelo);
		Cobra("roupa", string.Join(" + ", b.RoupasNoCorpoDeTeste().Select(VisualCatalog.NomeDoArquivo)), q.Traje);
		Cobra("olhos de gente por cima", b.OlhosVisiveisDeTeste.ToString(), "False");
		Cobra("camada apagada", Apagadas481(b, k), "");
		return string.Join("; ", falta);
	}

	/// <summary>As camadas do numero <paramref name="k"/> que o motor NAO esta desenhando agora.</summary>
	private static string Apagadas481(CharacterVisual b, int k) => string.Join(' ', new[]
		{ "corpo", Quatro481[k].Traje.Length > 0 ? "roupa0" : "corpo", Quatro481[k].Cabelo.Length > 0 ? "cabelo" : "corpo" }.Distinct().Except(b.CamadasAcesasDeTeste()));

	/// <summary>A forma esta desenhada neste corpo: o corpo dela, uma peca colada, a aura ou a nuvem (a do Ultra Ego e so nuvem e raio).</summary>
	private static bool ComForma481(int id) =>
		Boneco(id) is { } b && (b.CorpoDaFormaVisivelDeTeste || b.ColadasDeTeste > 0 || b.AuraDaFormaDeTeste > 0.001f
			|| b.GetParent()?.GetNodeOrNull<NebulosaDaForma>("Nebulosa") is { ForcaDeTeste: > 0.001f });

	private async Tarefa OsQuatro481(GameServer srv, int eu, Vec2 chao)
	{
		_chao = chao;
		srv.Palco481_Por(eu, new Vec2(chao.X + 5 * T, chao.Y - 5 * T), Facing.South);

		// ---- antes e depois, no mesmo lugar: a arte antiga, e a folha que o jogo veste hoje ----
		int[] ids = [];
		foreach (bool antes in new[] { true, false })
		{
			Geracoes480.OriginaisDaBancada = antes;
			try
			{
				ids = Nascer481(srv, eu);
				await Ate(() => ids.All(i => Boneco(i)?.FolhaDoCorpo != null), 12);
				await Segundos(1.2);
				await Enquadrar(new Vec2(Em(4.5).X, chao.Y - 4), 4.5f);
				await Foto("70-os-quatro" + (antes ? "-antes" : ""));
				for (int k = 0; k < 4; k++)
				{
					string falta = OQueFalta481(k, ids[k]);
					Prova(antes ? falta.StartsWith("folha []", StringComparison.Ordinal) : falta.Length == 0,
						$"T7.1 {Moldes481[k]} {(antes ? "CONTRAPROVA na arte antiga" : "de folha propria")}: {falta}");
				}
			}
			finally { Geracoes480.OriginaisDaBancada = false; }
			if (!antes) break;
			srv.Palco481_Limpar();
			await Segundos(0.6);
		}
		foreach (var (rumo, nome) in new[] { (Facing.East, "lado"), (Facing.North, "costas"), (Facing.West, "outro-lado") })
		{
			foreach (int i in ids) srv.Palco481_Virar(i, rumo);
			await Segundos(0.4);
			await Foto("71-os-quatro-" + nome);
		}
		foreach (int i in ids) { srv.Palco481_Virar(i, Facing.South); srv.Palco481_Guarda(i, true); }
		await Segundos(0.4);
		await Foto("72-os-quatro-guarda");
		foreach (int i in ids) { srv.Palco481_Guarda(i, false); srv.Palco481_SabeReunir(i); srv.Palco481_Carga(i, true); }
		Prova(await Ate(() => ids.All(i => Pose(i).StartsWith("powerup")), 3), $"T7.2 os quatro no quadro do C: {string.Join(' ', ids.Select(Pose))}");
		await Segundos(0.5);
		await Foto("73-os-quatro-carga");
		foreach (int i in ids) srv.Palco481_Carga(i, false);
		await Segundos(0.6);

		// ---- todos os quadros da folha, um por casa ----
		for (int k = 0; k < 4; k++) await Prancha481(k, ids[k]);
		for (int k = 0; k < 4; k++) await Ferido481(k, ids[k]);
		for (int k = 2; k < 4; k++) await Ferido481(k, ids[k], true);
		for (int k = 0; k < 4; k++) Boneco(ids[k])?.Ferir(new MascaraDeFeridas(0xBB, 0xBB, 0xBB, 0xBB, 0xBB), ids[k]);
		await Segundos(0.2);
		await Foto("78-os-quatro-feridos");
		for (int k = 0; k < 4; k++) Boneco(ids[k])?.Ferir(default, ids[k]);

		// ---- as formas que aparecem na tela: a do treino e a do desafio do Bills ----
		foreach (string forma in new[] { "ultra_ego", BillsEWhis.IdDaFury })
		{
			bool antes = ComForma481(ids[3]), vestiu = srv.Palco481_Forma(ids[3], forma), entrou = await Ate(() => ComForma481(ids[3]), 5);
			await Segundos(1.6);
			string falta = OQueFalta481(3, ids[3]);
			Prova(!antes && vestiu && entrou && falta.Length == 0, $"T7.3 o Bills em {forma}, inteiro (a forma na tela: antes {antes}, depois {entrou}): {falta}");
			await Foto("74-bills-" + forma);
			srv.Palco481_SairDaForma(ids[3]);
			Prova(await Ate(() => !ComForma481(ids[3]), 5), $"T7.3 e {forma} sai da tela");
			await Segundos(0.4);
		}
		await Chegada481(srv, eu);
		await Retratos481(srv, eu);

		// ---- a queda e o cadaver ----
		foreach (int i in ids) srv.Palco481_Nocaute(i);
		Prova(await Ate(() => ids.All(i => Pose(i).StartsWith("ko")), 3), $"T7.5 os quatro caidos: {string.Join(' ', ids.Select(Pose))}");
		await Segundos(0.6);
		await Foto("76-os-quatro-nocaute");
		int[] mortos = [.. ids.Select(srv.Palco481_Morte)];
		await Ate(() => mortos.All(i => Boneco(i)?.FolhaDoCorpo != null), 8);
		await Segundos(0.6);
		for (int k = 0; k < 4; k++)
		{
			string falta = OQueFalta481(k, mortos[k]);
			Prova(falta.Length == 0, $"T7.6 o cadaver de {Moldes481[k]} conserva a folha, a roupa e o cabelo: {falta}");
		}
		await Foto("77-os-quatro-cadaver");
		srv.Palco481_Limpar();
		await Segundos(0.6);

		// ---- a luta, dois a dois, inteiros a cada golpe ----
		ids = Nascer481(srv, eu);
		bool nasceram = await Ate(() => ids.All(i => Folha(i).Length > 0), 12);
		int[] lugar = [2, 3, 6, 7];
		HashSet<string>[] vistos = [[], [], [], []];
		int Golpes() => vistos.SelectMany(v => v).Distinct().Count();
		bool Viu(int k)
		{
			if (Familia(Pose(ids[k])) is not { Length: > 0 } f) return false;
			vistos[k].Add(f);
			return true;
		}
		for (int golpe = 0; nasceram && golpe < 28 && (golpe < 8 || Golpes() < 4 || vistos.Any(v => v.Count == 0)); golpe++)
		{
			for (int k = 0; k < 4; k++)
			{
				srv.Palco481_Inteiro(ids[k]);
				srv.Palco481_Por(ids[k], Em(lugar[k]), k % 2 == 0 ? Facing.East : Facing.West);
			}
			await Segundos(0.8);
			World.Instancia?.DecalquesDeTeste?.Limpar();
			int vez = golpe % 2, outro = 2 + vez;
			srv.Palco481_Golpe(ids[vez], ids[1 - vez]);
			srv.Palco481_Golpe(ids[outro], ids[3 - vez]);
			bool um = false, dois = false;
			await Ate(() => (um |= Viu(vez)) & (dois |= Viu(outro)), 0.8);
			if (golpe < 8) { await Ate(() => Boneco(ids[vez])!.QuadroDeTeste481 > 0, 0.3); await Foto("75-golpe-" + (golpe + 1)); }
			await Ate(() => Familia(Pose(ids[vez])).Length == 0 && Familia(Pose(ids[outro])).Length == 0, 1.2);
		}
		Prova(nasceram && Golpes() == 4 && vistos.All(v => v.Count > 0),
			"T7.4 os quatro batem, e saem os quatro golpes: " + string.Join(" | ", vistos.Select((v, k) => Moldes481[k] + " " + string.Join(' ', v))));
		srv.Palco481_Limpar();
		await Segundos(0.6);
	}

	// Uma tela a parte, transparente, com uma casa de 48 pontos por boneco.
	private const int Casa481 = 48;

	private SubViewport Tela481(int colunas, int linhas)
	{
		var tela = new SubViewport
		{
			Size = new Vector2I(colunas * Casa481, linhas * Casa481), World2D = new World2D(), Disable3D = true, TransparentBg = true,
			CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always, RenderTargetClearMode = SubViewport.ClearMode.Always,
		};
		AddChild(tela);
		return tela;
	}

	private static Vector2 Centro481(int coluna, int linha) => new(coluna * Casa481 + Casa481 / 2, linha * Casa481 + Casa481 / 2);

	/// <summary>Os pontos desenhados na tela a parte (RGBA, linha a linha), gravados tambem como foto. A tela e desfeita.</summary>
	private async System.Threading.Tasks.Task<byte[]> Revelar481(SubViewport tela, string foto)
	{
		for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		using var img = tela.GetTexture().GetImage();
		bool gravou = img.SavePng($"user://telas481-{foto}.png") == Error.Ok;
		tela.QueueFree();
		if (!gravou) return [];
		img.Convert(Image.Format.Rgba8);
		return img.GetData();
	}

	/// <summary>Os pontos de uma casa que passam na pergunta (o endereco do ponto, em RGBA).</summary>
	private static int Pontos481(int colunas, int coluna, int linha, Func<int, bool> conta)
	{
		int n = 0;
		for (int y = 0; y < Casa481; y++)
			for (int x = 0; x < Casa481; x++)
				if (conta(((linha * Casa481 + y) * colunas * Casa481 + coluna * Casa481 + x) * 4)) n++;
		return n;
	}

	// OS QUATRO FERIDOS, em oito poses: inteiro, todo ferido, e sem cada braco e cada perna. A ferida pinta e nao muda o contorno; o membro some, e com ele
	// o pedaco do desenho que ficaria solto no ar (a saia, o chifre do ombro, o rabo).
	private async Tarefa Ferido481(int k, int id, bool defeito = false)
	{
		byte[] mapa = Geracoes480.Membros(false, Boneco(id)?.FolhaDoCorpo).Pontos;
		var quadros = new List<int>();
		Geracoes480.RaboCaiComOMembroDeTeste = defeito;
		if (World.Instancia?.LookDeTeste(id) is not { } l || VistosDeGente.Catalogo is not { } cat) { Prova(false, "T7.8 sem ficha"); return; }
		(string Pose, Facing Dir)[] poses =
		[
			("default", Facing.South), ("default", Facing.North), ("default", Facing.East), ("default", Facing.West),
			("flight", Facing.East), ("attack", Facing.South), ("kick", Facing.East), ("ko", Facing.East),
		];
		MascaraDeFeridas[] casos =
			[default, new(0xFF, 0xFF, 0xFF, 0xFF, 0xFF), new(0, 0, 0, 0, 0, 1), new(0, 0, 0, 0, 0, 2), new(0, 0, 0, 0, 0, 4), new(0, 0, 0, 0, 0, 8)];
		int colunas = poses.Length;
		// a ultima linha e o corpo sem roupa: a roupa solta rasga e mostra o chao, como a de todo lutador, mas o corpo nao pode furar
		var nu = l.Ap.Copiar();
		nu.Roupa.Clear();
		SubViewport tela = Tela481(colunas, casos.Length + 1);
		for (int i = 0; i < (casos.Length + 1) * colunas; i++)
		{
			(string pose, Facing dir) = poses[i % colunas];
			var v = new CharacterVisual { Position = Centro481(i % colunas, i / colunas), ProcessMode = ProcessModeEnum.Disabled };
			tela.AddChild(v);
			v.Vestir(cat, i / colunas < casos.Length ? l.Ap : nu, l.Raca, l.Genero);
			v.SetMotion(dir, false);
			v.SetState(pose);
			v.QuadroDoCorpoPresoDeTeste = 0;
			if (i >= colunas && i / colunas < casos.Length) v.Ferir(casos[i / colunas], 5);
			v._Process(0);
			var corpo = v.CamadasDeTeste().First(c => c.Nome == "corpo").Sprite;
			quadros.Add(corpo.SpriteFrames.GetFrameTexture(corpo.Animation, corpo.Frame) is AtlasTexture a
				? (int)a.Region.Position.Y / 32 * 16 + (int)a.Region.Position.X / 32 : 0);
		}
		byte[] p = await Revelar481(tela, "ferido-" + Moldes481[k] + (defeito ? "-defeito" : ""));
		Geracoes480.RaboCaiComOMembroDeTeste = false;
		if (p.Length == 0) { Prova(false, "T7.8 sem foto"); return; }
		int Volta(int caso) => caso * Casa481 * colunas * Casa481 * 4;
		int Conta(int caso, Func<int, bool> conta) => Enumerable.Range(0, colunas).Sum(c => Pontos481(colunas, c, caso, conta));
		// o cabelo e o aro do Whis e o rabo do Bills sao da folha do corpo, e nao se ferem: os pontos (0, 0, 0) do mapa dela. O corpo comeca no ponto (8, 8).
		int livres = 0, manchados = 0;
		for (int i = 0; i < colunas * 1024; i++)
		{
			int c = i / 1024, x = i % 32, y = i / 32 % 32, q = quadros[colunas + c];
			int ali = ((Casa481 + 8 + y) * colunas * Casa481 + c * Casa481 + 8 + x) * 4;
			if (mapa[((q / 16 * 32 + y) * 512 + q % 16 * 32 + x) * 3 + 1] != 0 || p[ali - Volta(1) + 3] <= 127) continue;
			livres++;
			if (BitConverter.ToUInt32(p, ali) != BitConverter.ToUInt32(p, ali - Volta(1))) manchados++;
		}
		Prova(k < 2 ? livres == 0 : livres > 300 && (defeito ? manchados > 100 : manchados == 0),
			$"T7.8 {Moldes481[k]}{(defeito ? " CONTRAPROVA no mapa de gente" : "")}: {manchados} ponto(s) manchados de {livres} do cabelo, do aro e do rabo");
		if (defeito) return;
		int pintados = Conta(1, i => BitConverter.ToUInt32(p, i) != BitConverter.ToUInt32(p, i - Volta(1)));
		int contorno = Conta(1, i => p[i + 3] > 127 ? p[i - Volta(1) + 3] <= 127 : p[i + Volta(casos.Length - 1) + 3] > 127);
		int rasgo = Conta(1, i => p[i + 3] <= 127 && p[i - Volta(1) + 3] > 127 && p[i + Volta(casos.Length - 1) + 3] <= 127);
		var sumiu = Enumerable.Range(2, 4).Select(c => Conta(c, i => p[i + 3] <= 127 && p[i - Volta(c) + 3] > 127)).ToArray();
		var soltos = Enumerable.Range(2, 4).Select(c => Enumerable.Range(0, colunas)
			.Sum(x => Math.Max(0, Solto481(p, colunas, x, c) - Solto481(p, colunas, x, 0)))).ToArray();
		Prova(pintados > 200 && contorno == 0 && sumiu.All(n => n > 60) && soltos.Sum() == 0,
			$"T7.8 {Moldes481[k]} ferido: {pintados} pontos pintados, {contorno} no contorno ({rasgo} so da roupa); sem cada membro somem {string.Join(' ', sumiu)} "
			+ $"e ficam soltos {string.Join(' ', soltos)}");
	}

	/// <summary>Quantos pontos desta casa ficam fora do pedaco maior do desenho (vizinhanca de oito).</summary>
	private static int Solto481(byte[] p, int colunas, int coluna, int linha)
	{
		bool Tem(int x, int y) => p[((linha * Casa481 + y) * colunas * Casa481 + coluna * Casa481 + x) * 4 + 3] > 127;
		var visto = new bool[Casa481 * Casa481];
		int todos = 0, maior = 0;
		for (int i = 0; i < visto.Length; i++)
		{
			if (visto[i] || !Tem(i % Casa481, i / Casa481)) continue;
			int n = 0;
			var fila = new Stack<int>([i]);
			visto[i] = true;
			while (fila.TryPop(out int j))
			{
				n++;
				for (int d = 0; d < 9; d++)
				{
					int x = j % Casa481 + d % 3 - 1, y = j / Casa481 + d / 3 - 1;
					if (x < 0 || y < 0 || x >= Casa481 || y >= Casa481 || visto[y * Casa481 + x] || !Tem(x, y)) continue;
					visto[y * Casa481 + x] = true;
					fila.Push(y * Casa481 + x);
				}
			}
			todos += n;
			maior = Math.Max(maior, n);
		}
		return todos - maior;
	}

	/// <summary>
	/// Abre uma tela de retratos com as folhas que esta maquina ainda nao montou, e diz quanto a thread da tela esperou por elas, por quantas, e em
	/// quantos segundos os retratos se vestiram. Com o defeito ligado eles se vestem no quadro em que a tela abre.
	/// </summary>
	private async System.Threading.Tasks.Task<(bool Vestiu, double Ms, int Folhas, double S)> SemFolhas481(
		bool defeito, Action abrir, Func<bool> aberta, Func<bool> vestidos)
	{
		Geracoes480.LiberarAmostras();
		FolhasPresas.EsperasDeTeste = [];
		double antes = FolhasPresas.EsperaDeTeste;
		CharacterVisual.RetratoNaHoraDeTeste = defeito;
		try
		{
			abrir();
			await Ate(aberta, 4);
		}
		finally { CharacterVisual.RetratoNaHoraDeTeste = false; }
		ulong t0 = Time.GetTicksMsec();
		bool vestiu = await Ate(vestidos, 4);
		int folhas = FolhasPresas.EsperasDeTeste.Count;
		_esperou481 = string.Join(", ", FolhasPresas.EsperasDeTeste.Take(6).Select(f => f.GetFile()));
		FolhasPresas.EsperasDeTeste = null;
		return (vestiu, FolhasPresas.EsperaDeTeste - antes, folhas, (Time.GetTicksMsec() - t0) / 1000.0);
	}

	private void ProvaDaEspera481(string caso, bool defeito, (bool Vestiu, double Ms, int Folhas, double S) m, string falta = "") =>
		Prova(m.Vestiu && falta.Length == 0 && (defeito ? m.Folhas >= 4 && m.Ms > 8 : m.Folhas == 0 && m.Ms < 2 && m.S < 0.6),
			$"{caso}{(defeito ? " CONTRAPROVA vestido na hora" : ", com as folhas vindo de fora")}: a tela esperou {m.Ms:0.0} ms por {m.Folhas} folha(s), "
			+ $"vestido em {m.S:0.00} s {falta} {(defeito ? "" : _esperou481)}");
	private string _esperou481 = "";

	// O RETRATO DA CHEGADA: ele aparece inteiro, ainda na entrada da cena, e a tela nao espera por folha nenhuma. O Vegeta veste quatro camadas (o corpo, os
	// olhos, a armadura e o cabelo: o rabo so vem com o corpo do mundo); cada um dos quatro, uma ou duas.
	private async Tarefa Chegada481(GameServer srv, int eu)
	{
		int id = srv.Palco481_Npc(eu, "vegeta_saiyajin", Em(9.8), Facing.South);
		await Ate(() => Boneco(id)?.FolhaDoCorpo != null, 8);
		foreach (bool defeito in new[] { true, false })
		{
			int cenas = CenaDaChegada.CenasDeTeste;
			string[] camadas = [];
			var m = await SemFolhas481(defeito, () => srv.Palco481_Chegada(id), () => CenaDaChegada.CenasDeTeste > cenas,
				() => (camadas = CenaDaChegada.NaTelaDeTeste?.CamadasDoRetratoDeTeste ?? []).Length > 0);
			ProvaDaEspera481($"T7.9 o retrato da chegada do Vegeta ({string.Join(' ', camadas)})", defeito, m,
				string.Join(' ', new[] { "corpo", "olho", "roupa0", "cabelo" }.Except(camadas).Select(c => "sem " + c)));
			if (!defeito) { await Segundos(1.2); await Foto("79-chegada-do-vegeta"); }
		}
		await Ate(() => CenaDaChegada.NaTelaDeTeste == null, CenaDaChegada.Duracao + 2);
	}

	// AS DUAS LISTAS DE RETRATOS: a da mente, com os chefes, e a da aba People, com os quatro que o anfitriao acabou de ver.
	private async Tarefa Retratos481(GameServer srv, int eu)
	{
		string[] chefes = [.. Moldes481, "androide_17", "jeice", "recoome", "raditz", "nappa", "vegeta_saiyajin", "broly_vampa"];
		foreach (bool defeito in new[] { true, false })
		{
			CharacterVisual[] NaLista() => TelaDaMente.Instancia is { NaTela: true } t ? [.. t.FindChildren("Boneco", "", true, false).OfType<CharacterVisual>()] : [];
			var m = await SemFolhas481(defeito, () => srv.Palco481_FotoNaMente(eu, chefes), () => NaLista().Length >= 5,
				() => NaLista() is { Length: >= 5 } l && l.All(b => b.FolhaDoCorpo != null));
			ProvaDaEspera481($"T7.10 a lista da mente com {NaLista().Length} retratos", defeito, m);
			if (!defeito) { await Segundos(0.3); await Foto("80-lista-da-mente"); }
			srv.Palco481_FecharAMente(eu);
			await Ate(() => TelaDaMente.Instancia is not { NaTela: true }, 3);

			var mural = new HBoxContainer();
			CharacterVisual[] NoMural() => [.. mural.FindChildren("Boneco", "", true, false).OfType<CharacterVisual>()];
			var p = await SemFolhas481(defeito, () =>
			{
				foreach (string molde in Moldes481) mural.AddChild(MenuJogo.RetratoDeTeste(srv.Palco481_NomeDoMolde(molde)));
				AddChild(mural);
			}, () => true, () => NoMural() is { Length: 4 } l && l.All(b => b.FolhaDoCorpo != null));
			ProvaDaEspera481("T7.11 os retratos dos quatro na aba People", defeito, p,
				NoMural() is { Length: 4 } todos ? string.Join(' ', todos.Select(Apagadas481)).Trim() : "faltou retrato");
			mural.QueueFree();
		}
	}

	// Cada casa da folha desenhada pelo jogo, em tamanho natural, com a ficha que veio pela rede: 16 por linha, de 48 em 48 pontos. A montagem que foi
	// olhada quadro a quadro fora do jogo tem de dar a mesma coisa.
	private async Tarefa Prancha481(int k, int id)
	{
		string molde = Moldes481[k];
		if (World.Instancia?.LookDeTeste(id) is not { } l || VistosDeGente.Catalogo is not { } cat) { Prova(false, "T7.7 sem ficha pra prancha " + molde); return; }
		SubViewport tela = Tela481(16, 13);
		var feitas = new HashSet<int>();
		int trocadas = 0, apagadas = 0;
		foreach (var (pose, quadros) in Geracoes480.Poses)
			for (int fase = 0; fase < quadros.Length; fase++)
			{
				int casa = (int)quadros[fase][0], corte = pose.LastIndexOf('_');
				if (!feitas.Add(casa)) continue;
				(string estado, Facing dir) = corte < 0 ? (pose, Facing.South) : (pose[..corte], pose[(corte + 1)..] switch
				{
					"north" => Facing.North, "east" => Facing.East, "west" => Facing.West, _ => Facing.South,
				});
				var v = new CharacterVisual { Position = Centro481(casa % 16, casa / 16), ProcessMode = ProcessModeEnum.Disabled };
				tela.AddChild(v);
				v.Vestir(cat, l.Ap, l.Raca, l.Genero);
				v.SetMotion(dir, estado == "walk");
				v.SetState(estado == "walk" ? "default" : estado);
				v.QuadroDoCorpoPresoDeTeste = fase;
				v._Process(0);
				if (v.CamadasDeTeste().First(c => c.Nome == "corpo").Sprite is var s && (s.Animation != pose || s.Frame != fase)) trocadas++;
				if (Apagadas481(v, k).Length > 0) apagadas++;
			}
		byte[] p = await Revelar481(tela, "prancha-" + molde);
		// o quadro que menos mostra e o do nocaute de frente
		int menor = p.Length == 0 ? 0 : feitas.Min(c => Pontos481(16, c % 16, c / 16, i => p[i + 3] > 127));
		Prova(feitas.Count == 193 && trocadas == 0 && apagadas == 0 && menor >= 140,
			$"T7.7 a prancha de {molde}: {feitas.Count} quadros, {trocadas} fora da pose pedida, {apagadas} com camada apagada, {menor} pontos no mais vazio");
	}
}
#endif
