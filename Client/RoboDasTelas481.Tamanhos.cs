#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Combat;
using Jandirus.Core.Forms;
using Jandirus.Core.Npc;
using Jandirus.Core.Races;
using Jandirus.Core.World;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-23, o pedido 482) O TAMANHO DO CORPO NA TELA -- o dono: *"todos q tiverem com o corpo [versao] kid/teen serao sempre [small] [...] escolher o
// tamanho so aplica ao ficar adulto [...] small serao levemente menores q um de tamanho medio, e o large levemente maior"*. Os corpos chegam pela rede,
// com a escolha escrita na ficha do servidor. `--so-tamanhos482` roda so esta parte. As regras e os atributos sao da `--tamanhoteste`.
internal partial class RoboDasTelas481
{
	private const float Menor482 = 29f / 32, Maior482 = 35f / 32;

	/// <summary>A folha do corpo que esta NA TELA: a da forma, quando ela troca o corpo (o inchado, o SSJ4, a Forma Pura), ou a de sempre.</summary>
	private static string FolhaNaTela482(int id) =>
		Boneco(id)?.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpodaforma" && c.Sprite.IsVisibleInTree() && c.Sprite.SpriteFrames != null).Sprite is { } s
			? s.SpriteFrames.GetMeta("g480", "").AsString() : Folha(id);
	private static string Medida482(int id) => $"{FolhaNaTela482(id)} {Boneco(id)?.PorteDeTeste:0.###}";
	private static bool Mede482(int id, string folha, float porte) =>
		FolhaNaTela482(id) == folha && Boneco(id) is { } b && Mathf.IsEqualApprox(b.PorteDeTeste, porte) && b.CamadasDeTeste().Where(c => c.Sprite.IsVisibleInTree())
			.All(c => Mathf.IsEqualApprox(c.Sprite.Scale.Y, porte));

	private async Tarefa OsTamanhos482(GameServer srv, int eu, Vec2 chao)
	{
		_chao = chao;
		srv.Palco481_Por(eu, new Vec2(chao.X + 5 * T, chao.Y - 5 * T), Facing.South);
		string[] saiyajin = ["Clothes_SaiyanSuit"], gi = ["Clothes_TurtleSuit"];

		// ---- a fila das idades e das escolhas ----
		// a mulher nao tem folha inchada: a do corpo dela fica Large, como os atributos
		(string Genero, int Idade, string Porte, string Forma, string Folha, float Escala)[] fila =
		[
			("Male", 14, "Large", "", "J41", 1), ("Male", 15, "Small", "", "A41", Menor482), ("Male", 15, "Medium", "", "A41", 1),
			("Male", 15, "Large", "", "A41", Maior482), ("Male", 30, "Small", "legendary", "AMusculo", Maior482),
			("Female", 30, "Medium", "legendary", "A40", Maior482), ("Male", 14, "Medium", "legendary", "JMusculo", 1),
			("Male", 30, "Small", "grade2", "A41", Menor482), ("Male", 30, "Medium", "grade3", "AMusculo", Maior482),
			("Male", 14, "Large", "ssj4", "Roupas/Adulto/SSj4_Body", Maior482),
		];
		var ids = new List<int>();
		for (int i = 0; i < fila.Length; i++)
		{
			string corte = fila[i].Genero == "Female" ? "Caulifla" : fila[i].Idade < 15 ? "Kid Gohan" : "Goku";
			ids.Add(srv.Palco481_Corpo(eu, new Vec2(chao.X + i * 36, chao.Y), "Saiyan", fila[i].Genero, fila[i].Idade, Ficha(0, corte, saiyajin), Facing.South,
				fila[i].Porte));
		}
		await Ate(() => ids.All(i => Folha(i).Length > 0), 10);
		bool vestiu = true;
		for (int i = 0; i < fila.Length; i++) if (fila[i].Forma.Length > 0) vestiu &= srv.Palco481_Forma(ids[i], fila[i].Forma);
		await Enquadrar(new Vec2(chao.X + 162, chao.Y - 6), 3.4f);
		await Ate(() => fila.Select((f, i) => Mede482(ids[i], f.Folha, f.Escala)).All(x => x), 6);
		await Segundos(2);
		for (int i = 0; i < fila.Length; i++)
			Prova(vestiu && Mede482(ids[i], fila[i].Folha, fila[i].Escala),
				$"T8.1 Saiyajin {fila[i].Genero} de {fila[i].Idade} anos, {fila[i].Porte}, {(fila[i].Forma.Length > 0 ? fila[i].Forma : "base")}: {Medida482(ids[i])}");
		await Foto("80-tamanhos");
		foreach (var (rumo, nome) in new[] { (Facing.East, "lado"), (Facing.North, "costas") })
		{
			foreach (int i in ids) srv.Palco481_Virar(i, rumo);
			await Segundos(0.4);
			await Foto("80-tamanhos-" + nome);
		}
		CharacterVisual.TamanhoSoNoServidorDeTeste = true;
		foreach (int i in ids) srv.Palco481_Aureola(i, true);   // a ficha chega de novo, e o boneco se mede de novo
		await Segundos(0.8);
		int erra = fila.Where((f, i) => !Mede482(ids[i], f.Folha, f.Escala)).Count();
		CharacterVisual.TamanhoSoNoServidorDeTeste = false;
		Prova(erra == fila.Count(f => f.Escala != 1), $"T8.2 CONTRAPROVA, o desenho igual pra todos: {erra} medidas erradas");
		foreach (int i in ids) srv.Palco481_Aureola(i, false);
		Prova(await Ate(() => fila.Select((f, i) => Mede482(ids[i], f.Folha, f.Escala)).All(x => x), 5), "T8.2 sem o defeito, as dez medidas certas de novo");

		// ---- sair da forma ----
		foreach (int i in ids.Skip(4)) srv.Palco481_SairDaForma(i);
		(string, float)[] depois = [("A41", Menor482), ("A40", 1), ("J41", 1), ("A41", Menor482), ("A41", 1), ("J41", 1)];
		bool voltou = await Ate(() => depois.Select((d, k) => Mede482(ids[4 + k], d.Item1, d.Item2)).All(x => x), 6);
		Prova(voltou, $"T8.3 fora da forma cada um volta ao tamanho dele: {string.Join(" | ", ids.Skip(4).Select(Medida482))}");
		await Segundos(0.6);
		await Foto("81-tamanhos-sem-forma");
		srv.Palco481_Limpar();
		await Segundos(0.6);

		// ---- quem nunca e crianca, quem so existe crianca, e quem encolhe com a forma ----
		(string Raca, string Genero, int Corpo, int Idade, string Porte, string Folha, float Escala)[] outros =
		[
			("Human", "Female", 0, 17, "Large", "J40", 1), ("Human", "Female", 0, 18, "Large", "A40", Maior482), ("Namekian", "Male", 0, 2, "Small", "J", 1),
			("Namekian", "Male", 0, 3, "Small", "A", Menor482), ("Majin", "Male", 0, 1, "Large", "A131", Maior482), ("Majin", "Male", 0, 1, "Large", "A138", 1),
			("BioAndroid", "Male", 0, 1, "Large", "", Maior482), ("Makyo", "Male", 0, 40, "Large", "A31", 1), ("Frost Demon", "Male", 0, 1, "Large", "", Maior482),
		];
		ids.Clear();
		for (int i = 0; i < outros.Length; i++)
		{
			Appearance ap = Ficha(outros[i].Corpo, outros[i].Raca == "Human" ? "Android 18" : "Bald", outros[i].Raca == "Human" ? gi : []);
			if (outros[i].Raca == "Frost Demon") ap.FormasDeFrost = ["Frostdemon Form 4"];
			ids.Add(srv.Palco481_Corpo(eu, new Vec2(chao.X + i * 36, chao.Y), outros[i].Raca, outros[i].Genero, outros[i].Idade, ap, Facing.South, outros[i].Porte));
		}
		ids.Add(srv.Palco481_Npc(eu, TorneioDoCell.MoldeDoCellJr, new Vec2(chao.X + outros.Length * 36, chao.Y), Facing.South));
		await Ate(() => ids.All(i => Boneco(i)?.FolhaDoCorpo != null), 10);
		vestiu = srv.Palco481_Forma(ids[5], Catalogo.IdDaFormaPura);
		await Ate(() => FolhaNaTela482(ids[5]) == "A138", 6);
		await Segundos(1.5);
		for (int i = 0; i < outros.Length; i++)
		{
			var o = outros[i];
			float porte = Boneco(ids[i])?.PorteDeTeste ?? 0;
			string vista = FolhaNaTela482(ids[i]);
			bool folha = o.Folha.Length > 1 ? vista == o.Folha : o.Folha.Length == 0 || vista.StartsWith(o.Folha, StringComparison.Ordinal);
			Prova(folha && Mathf.IsEqualApprox(porte, o.Escala), $"T8.4 {o.Raca} {o.Genero} de {o.Idade} anos, {o.Porte}: {Medida482(ids[i])}");
		}
		Prova(vestiu && Mede482(ids[^1], "V304", 1), $"T8.4 o Cell Jr: {Medida482(ids[^1])}");
		await Foto("82-outras-racas");
		srv.Palco481_Limpar();
		await Segundos(0.4);

		// ---- o filho: bebe, jovem, adulto no tamanho escolhido, no proprio corpo do robo ----
		srv.Palco481_Por(eu, new Vec2(chao.X + 162, chao.Y), Facing.South);
		srv.Palco481_Eu(eu, "Halfbreed", "Male", 0, Ficha(0, "Goten", gi));
		srv.Palco481_Tamanho(eu, "Large");
		srv.Palco481_Bebe(eu, true);
		bool bebe = await Ate(() => Folha(eu).Length == 0 && Mathf.IsEqualApprox(Boneco(eu)!.PorteDeTeste, 1), 5);
		await Segundos(0.5);
		await Foto("83-filho-bebe");
		srv.Palco481_Bebe(eu, false);
		srv.Palco481_Idade(eu, 14);
		bool jovem = await Ate(() => Mede482(eu, "J41", 1), 5);
		await Segundos(0.5);
		await Foto("84-filho-jovem");
		string crianca = await TamanhoNaAba482();
		srv.Palco481_Idade(eu, 15);
		bool adulto = await Ate(() => Mede482(eu, "A41", Maior482), 5);
		await Segundos(0.5);
		await Foto("85-filho-adulto");
		string crescido = await TamanhoNaAba482();
		Prova(bebe && jovem && adulto, $"T8.5 o filho meio-Saiyajin: bebe {bebe}, jovem aos 14 {jovem}, adulto Large aos 15 {adulto}: {Medida482(eu)}");
		srv.Palco481_Eu(eu, "Saiyan", "Male", 25, Ficha(0, "Goku", gi));
		srv.Palco481_Tamanho(eu, "Small");
		bool entrou = srv.Palco481_Forma(eu, "grade3");
		await Ate(() => Mede482(eu, "AMusculo", Maior482), 5);
		string inchado = await TamanhoNaAba482("86-aba-stats");
		srv.Palco481_SairDaForma(eu);
		Prova(crianca == "Small  ·  corpo de criança" && crescido == "Large" && entrou && inchado == "Large  ·  pela forma",
			$"T8.6 a linha da aba Stats: '{crianca}' -> '{crescido}'; no Grade 3 '{inchado}'");
		await RostoDoTamanho482(srv, eu);

		// ---- o macaco gigante fica do tamanho da arte dele, e devolve o escolhido ----
		int fera = srv.Palco481_Corpo(eu, new Vec2(chao.X + 60, chao.Y), "Saiyan", "Male", 30, Ficha(0, "Goku"), Facing.South, "Large");
		await Ate(() => Mede482(fera, "A41", Maior482), 6);
		bool virou = srv.Palco481_Forma(fera, Oozaru.IdRegular);
		bool triplo = await Ate(() => Boneco(fera) is { } b && Mathf.IsEqualApprox(b.PorteDeTeste, 1) && Mathf.IsEqualApprox(b.TamanhoDoCorpo, 3), 5);
		string medidaDaFera = $"{Boneco(fera)?.PorteDeTeste:0.###}, {Boneco(fera)?.TamanhoDoCorpo:0.###} corpos";
		await Foto("88-macaco");
		srv.Palco481_SairDaForma(fera);
		bool gente = await Ate(() => Mede482(fera, "A41", Maior482), 6);
		Prova(virou && triplo && gente, $"T8.12 o macaco de quem escolheu Large: {medidaDaFera}; de volta {Medida482(fera)}");
		srv.Palco481_Limpar();

		// ---- a nuvem do Ultra Instinto contorna o corpo do tamanho em que ele sai na tela ----
		int divino = srv.Palco481_Corpo(eu, new Vec2(chao.X + 60, chao.Y), "Saiyan", "Male", 30, Ficha(0, "Goku", gi), Facing.South, "Large");
		await Ate(() => Folha(divino).Length > 0, 6);
		string comNuvem = Catalogo.Todas.First(f => Catalogo.TemNebulosa(f) && Catalogo.CorpoAVista(f) == CorpoDeForma.Nenhum).Id;
		bool subiu = srv.Palco481_Forma(divino, comNuvem);
		NebulosaDaForma? Nuvem() => Boneco(divino)?.GetParent().GetNodeOrNull<NebulosaDaForma>("Nebulosa");
		await Ate(() => Nuvem() is { ForcaDeTeste: > 0.5f } && Boneco(divino)!.PorteDeTeste > 1, 6);
		await Segundos(0.6);
		(float topo, float pe) = Alturas482(Boneco(divino)!);
		float nuvem = Nuvem()?.SilhuetaDeTeste.Y * 2 ?? 0;
		Prova(subiu && Nuvem()?.ForcaDeTeste > 0.5f && Mathf.IsEqualApprox(Boneco(divino)!.PorteDeTeste, Maior482) && Math.Abs(nuvem - (pe - topo)) < 1.5f,
			$"T8.13 em {comNuvem}, a silhueta da nuvem tem {nuvem:0.#} de altura, e o corpo {pe - topo:0.#}");
		await Foto("89-nuvem");
		srv.Palco481_Limpar();

		// ---- o fundido: o tipo da fusao e o tamanho dividem um byte do fio ----
		int dono = srv.Palco481_Corpo(eu, chao, "Saiyan", "Male", 30, Ficha(0, "Goku"), Facing.South, "Large");
		int carona = srv.Palco481_Corpo(eu, new Vec2(chao.X + 36, chao.Y), "Saiyan", "Male", 30, Ficha(0, "Goku"), Facing.South, "Small");
		await Ate(() => Folha(dono).Length > 0, 6);
		string lido = "";
		void Leu(int id, string nome, string raca, string genero, Appearance ap, Jandirus.Core.Social.TipoDeFusao? tipo)
		{
			if (id == dono && tipo is { } f) lido = $"{f} {ap.Tamanho}";
		}
		GameClient cli = GameClient.Instance!;
		cli.PeerLooked += Leu;
		srv.Palco481_Fundir(dono, carona);
		await Ate(() => lido.Length > 0, 5);
		cli.PeerLooked -= Leu;
		Prova(lido == "Danca Grande", $"T8.10 o fundido de quem escolheu Large chega como '{lido}'");
		srv.Palco481_Separar(dono);
		srv.Palco481_Limpar();

		await CriacaoDoTamanho482();
		await PersonagensDoTamanho482();
		await RetratosDoTamanho482(cli, srv, eu);
		await Segundos(CenaDaChegada.Duracao);   // as fotos seguintes nao saem com a cena por cima, nem com o corpo do robo no meio da fila
		srv.Palco481_Por(eu, new Vec2(chao.X + 5 * T, chao.Y - 3 * T), Facing.South);
	}

	/// <summary>O topo e o pe do que o boneco desenha agora, no espaco dele.</summary>
	private static (float Topo, float Pe) Alturas482(CharacterVisual v)
	{
		var camadas = new List<(Texture2D Quadro, Vector2 Centro, bool Espelho, float Escala)>();
		v.SilhuetaDesenhada(camadas);
		(float topo, float pe) = (float.MaxValue, float.MinValue);
		foreach ((Texture2D quadro, Vector2 centro, _, float escala) in camadas)
		{
			Rect2I acesa = CharacterVisual.CaixaAcesaDoQuadro(quadro);
			if (acesa.Size.Y <= 0) continue;
			float cima = centro.Y + escala * (acesa.Position.Y - quadro.GetSize().Y / 2);
			(topo, pe) = (Math.Min(topo, cima), Math.Max(pe, cima + escala * acesa.Size.Y));
		}
		return (topo, pe);
	}

	/// <summary>O rosto do painel: a escala da foto vezes a do boneco e a mesma nos tres tamanhos, e inteira -- senao os pixels saem de larguras diferentes.</summary>
	private async Tarefa RostoDoTamanho482(GameServer srv, int eu)
	{
		Hud.Instancia!.Visible = true;
		foreach (string raca in new[] { "Saiyan", "Majin", "Saibaman" })   // o Saibaman nao tem camada de olhos: a escala dele sai da caixa do corpo
		{
			srv.Palco481_Eu(eu, raca, "Male", 30, Ficha(0, raca == "Saiyan" ? "Goku" : "Bald"));
			var fotos = new List<float>();
			foreach (string porte in new[] { "Medium", "Small", "Large" })
			{
				srv.Palco481_Tamanho(eu, porte);
				float escala = porte == "Small" ? Menor482 : porte == "Large" ? Maior482 : 1;
				await Ate(() => Mathf.IsEqualApprox(Boneco(eu)!.PorteDeTeste, escala), 5);
				await Segundos(0.6);
				fotos.Add(Hud.Instancia.PainelDeLutaDeTeste.Rosto.EscalaDeTeste * Boneco(eu)!.PorteDeTeste);
				await Foto($"87-rosto-{raca.ToLowerInvariant()}-{porte.ToLowerInvariant()}");
			}
			Prova(fotos.TrueForAll(f => Mathf.IsEqualApprox(f, fotos[0], 0.001f)) && Mathf.IsEqualApprox(fotos[0], MathF.Round(fotos[0]), 0.001f),
				$"T8.11 o rosto do {raca} no painel, Medium, Small e Large: {string.Join(" | ", fotos.Select(f => f.ToString("0.###")))}");
		}
		Hud.Instancia.Visible = false;
		srv.Palco481_Eu(eu, "Saiyan", "Male", 25, Ficha(0, "Goku", "Clothes_TurtleSuit"));
		srv.Palco481_Tamanho(eu, "Medium");
	}

	/// <summary>Os retratos que chegam por outro pacote: a lista de quem enfrentar na mente e a cena da chegada do chefe.</summary>
	private async Tarefa RetratosDoTamanho482(GameClient cli, GameServer srv, int eu)
	{
		foreach (var (nome, porte, idade) in new[] { ("Jovem", "Large", 10), ("Large", "Large", 30), ("Small", "Small", 30), ("Velho", "Medium", 81) })
			srv.Palco481_ConhecidoNaMente(eu, "Conhecido " + nome, porte, idade, Ficha(0, "Goku", "Clothes_TurtleSuit"));
		string Fotos() => string.Join(" | ", cli.OponentesDaMente.Where(o => o.Nome.StartsWith("Conhecido ", StringComparison.Ordinal)).OrderBy(o => o.Nome)
			.Select(o => $"{o.Nome} {o.Foto?.Tamanho}{(o.Foto?.Jovem480 == true ? " jovem" : "")}{(o.Foto?.CabeloDeVelho == true ? " grisalho" : "")}"));
		bool lista = await Ate(() => Fotos() == "Conhecido Jovem Grande jovem | Conhecido Large Grande | Conhecido Small Pequeno | Conhecido Velho Medio grisalho", 5);
		Prova(lista, $"T8.8 a lista da mente recebe o tamanho e a idade dos conhecidos: {Fotos()}");
		int? corpoDoJr = cli.OponentesDaMente.FirstOrDefault(o => o.Nome.StartsWith("Cell Jr", StringComparison.Ordinal)).Foto?.Corpo;
		Prova(corpoDoJr == TorneioDoCell.CorpoDoCellJr, $"T8.14 o Cell Jr da lista da mente tem o corpo dele: {corpoDoJr}");
		await Segundos(0.6);
		await Foto("95-lista-da-mente");
		srv.Palco481_ChefesNaMente(eu, SagaDoBuu.Molde, "cell", "freeza_namek");
		Appearance? DoChefe(string molde) => cli.OponentesDaMente.FirstOrDefault(o => o.Id == molde).Foto;
		bool chefes = await Ate(() => DoChefe(SagaDoBuu.Molde) != null, 5);
		Prova(chefes && DoChefe(SagaDoBuu.Molde)?.Corpo == SagaDoBuu.CorpoDoFatBoo && DoChefe("cell")?.Corpo == BioAndroids.IndiceDoCorpo(2)
			&& DoChefe("freeza_namek")?.FormasDeFrost.FirstOrDefault() == "Changling - Form 1",
			$"T8.15 o Boo, o Cell e o Freeza da lista estao no corpo em que aparecem: {DoChefe(SagaDoBuu.Molde)?.Corpo}, {DoChefe("cell")?.Corpo}, "
			+ $"{DoChefe("freeza_namek")?.FormasDeFrost.FirstOrDefault()}");
		await Segundos(0.4);
		foreach (ScrollContainer r in GetTree().Root.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().Where(r => r.IsVisibleInTree()))
			r.ScrollVertical = 9999;
		await Segundos(0.4);
		await Foto("95-lista-da-mente-chefes");
		srv.Palco481_FecharAMente(eu);
		await Segundos(0.4);

		GameClient.ChegadaDeChefe? chegou = null;
		void Ouviu(GameClient.ChegadaDeChefe c) => chegou = c;
		cli.ChefeChegou += Ouviu;
		var vistos = new List<string>();
		foreach (var (idade, tamanho) in new[] { (30, "Large"), (30, "Small"), (10, "Large"), (81, "Medium") })
		{
			chegou = null;
			int id = srv.Palco481_Corpo(eu, _chao, "Saiyan", "Male", idade, Ficha(0, "Goku"), Facing.South, tamanho);
			srv.Palco481_Chegada(id);
			await Ate(() => chegou != null, 4);
			vistos.Add($"{chegou?.Visual.Tamanho}{(chegou?.Visual.Jovem480 == true ? " jovem" : "")}{(chegou?.Visual.CabeloDeVelho == true ? " grisalho" : "")}");
			srv.Palco481_Limpar();
		}
		cli.ChefeChegou -= Ouviu;
		Prova(vistos.SequenceEqual(["Grande", "Pequeno", "Grande jovem", "Medio grisalho"]), $"T8.9 o retrato da chegada do chefe: {string.Join(" | ", vistos)}");
	}

	/// <summary>O que a linha "Tamanho" da aba Stats diz agora.</summary>
	private async System.Threading.Tasks.Task<string> TamanhoNaAba482(string foto = "")
	{
		var menu = MenuJogo.Instancia!;
		menu.Abrir();
		menu.IrPara("Stats");
		string valor = "";
		await Ate(() =>
		{
			Label[] textos = [.. menu.PaginaDeTeste("Stats")?.FindChildren("*", "Label", true, false).OfType<Label>() ?? []];
			int k = Array.FindIndex(textos, l => l.Text == "Tamanho");
			valor = k >= 0 && k + 1 < textos.Length ? textos[k + 1].Text : "";
			return valor.Length > 0;
		}, 3);
		await Segundos(0.6);   // a ficha do gesto de agora chega e a linha muda
		Label[] agora = [.. menu.PaginaDeTeste("Stats")?.FindChildren("*", "Label", true, false).OfType<Label>() ?? []];
		int onde = Array.FindIndex(agora, l => l.Text == "Tamanho");
		if (onde >= 0 && onde + 1 < agora.Length) valor = agora[onde + 1].Text;
		if (foto.Length > 0) await Foto(foto);
		menu.Fechar();
		await Quadros(3);
		return valor;
	}

	private async Tarefa CriacaoDoTamanho482()
	{
		var t = new CreationScreen { Name = "Criacao482" };
		AddChild(t);
		try
		{
			t.Reabrir();
			string[] gi = [Roupas + "Clothes_TurtleSuit.tres"];
			const string etapa = "TAMANHO DO CORPO";
			foreach (string porte in new[] { "Medium", "Small", "Large" })
			{
				bool abriu = t.Montar481DeTeste("Saiyan", "Male", 0, "Goku", 10, etapa, gi);   // 10 anos: a pagina mostra o adulto
				bool clicou = t.EscolherTamanho482DeTeste(porte);
				await Quadros(10);
				CharacterVisual boneco = t.Cores481DeTeste.Boneco;
				string folha = boneco.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
				float escala = porte == "Small" ? Menor482 : porte == "Large" ? Maior482 : 1;
				Prova(abriu && clicou && folha == "A41" && Mathf.IsEqualApprox(boneco.PorteDeTeste, escala) && t.NotaDoTamanho482DeTeste.Contains("15 anos"),
					$"T9.1 a pagina do tamanho em {porte}: {folha} {boneco.PorteDeTeste:0.###}; {t.NotaDoTamanho482DeTeste}");
				await Foto("90-criacao-" + porte.ToLowerInvariant());
			}
			t.Reabrir();   // desistiu, e cria outro sem passar pela pagina
			(string Porte, int Cartao) outro = t.Tamanho482DeTeste;
			t.Montar481DeTeste("Saiyan", "Male", 0, "Goku", 30, etapa, gi);
			await Quadros(4);
			float doOutro = t.Cores481DeTeste.Boneco.PorteDeTeste;
			Prova(outro == ("Medium", 0) && Mathf.IsEqualApprox(doOutro, 1), $"T9.8 o segundo personagem comeca no Medium: {outro}, na previa {doOutro:0.###}");

			// de volta a pagina da idade, o de 10 anos e jovem outra vez, e pequeno do proprio corpo
			t.Montar481DeTeste("Saiyan", "Male", 0, "Goku", 10, "QUEM É VOCÊ?", gi);
			await Quadros(8);
			CharacterVisual aos10 = t.Cores481DeTeste.Boneco;
			string jovem = aos10.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
			Prova(jovem == "J41" && Mathf.IsEqualApprox(aos10.PorteDeTeste, 1),
				$"T9.2 a pagina da idade mostra o de 10 anos jovem: {jovem} {aos10.PorteDeTeste:0.###}");
			await Foto("91-criacao-idade");

			var anos = new List<string>();
			foreach (var (raca, espera) in new[] { ("Human", "18 anos"), ("Namekian", "3 anos"), ("Majin", "já nasce"), ("BioAndroid", "já nasce") })
			{
				t.Montar481DeTeste(raca, "Male", 0, "Goku", 20, etapa, []);
				await Quadros(4);
				if (!t.NotaDoTamanho482DeTeste.Contains(espera)) anos.Add($"{raca}: {t.NotaDoTamanho482DeTeste}");
				if (raca == "Majin") await Foto("92-criacao-majin");
			}
			Prova(anos.Count == 0, $"T9.3 a nota diz a idade de cada raca: {string.Join("; ", anos)}");

			// o corpo sem folha de jovem (o do Gray) encolhe do mesmo jeito
			t.Montar481DeTeste("Gray", "Male", 0, "Bald", 30, etapa, []);
			bool grande = t.EscolherTamanho482DeTeste("Large");
			await Quadros(4);
			float adulto = t.Cores481DeTeste.Boneco.PorteDeTeste;
			t.Montar481DeTeste("Gray", "Male", 0, "Bald", 10, "QUEM É VOCÊ?", []);
			await Quadros(4);
			float crianca = t.Cores481DeTeste.Boneco.PorteDeTeste;
			Prova(grande && Mathf.IsEqualApprox(adulto, Maior482) && Mathf.IsEqualApprox(crianca, Menor482)
				&& t.NotaDaIdade482DeTeste == "Até completar 18 anos, o personagem é sempre Small.",
					$"T9.6 o Gray Large: adulto {adulto:0.###}, aos 10 anos {crianca:0.###}; {t.NotaDaIdade482DeTeste}");
			await Foto("96-criacao-gray");

			string[] sem = [.. t.Racas481DeTeste.Where(r => { t.Montar481DeTeste(r, "Male", 0, "Goku", 20, "QUEM É VOCÊ?",
				[]); return !t.Etapas481DeTeste.Contains(etapa); })];
			Prova(sem.SequenceEqual(["Makyo"]), $"T9.4 so o Makyo nao tem a pagina do tamanho: {string.Join(", ", sem)}");
			t.Montar481DeTeste("Makyo", "Male", 0, "Bald", 20, "QUEM É VOCÊ?", []);
			await Quadros(8);
			await Foto("93-criacao-makyo");
		}
		finally { t.QueueFree(); }
		await Quadros(4);
	}

	private async Tarefa PersonagensDoTamanho482()
	{
		var tela = new CharacterSelect { Name = "Selecao482", Layer = 9 };
		GetTree().Root.AddChild(tela);
		await Quadros(2);
		SlotInfo Vaga(string nome, string raca, int idade, Jandirus.Core.Races.Tamanho tamanho, string cabelo) => new()
		{
			Ocupado = true, Nome = nome, Raca = raca, Classe = "", Genero = "Male", Idade = idade, BP = 1000, Tamanho = tamanho,
			Visual = Ficha(0, cabelo, "Clothes_TurtleSuit"), RacaSorteada = "", LinhagemSorteada = "", ClasseDoFrost = "",
		};
		tela.Mostrar(
		[
			Vaga("Pequeno", "Saiyan", 20, Jandirus.Core.Races.Tamanho.Pequeno, "Goku"), Vaga("Medio", "Saiyan", 20, Jandirus.Core.Races.Tamanho.Medio, "Goku"),
			Vaga("Grande", "Saiyan", 20, Jandirus.Core.Races.Tamanho.Grande, "Goku"), Vaga("Crianca", "Saiyan", 10, Jandirus.Core.Races.Tamanho.Grande, "Kid Gohan"),
		]);
		await Quadros(12);
		string medidas = string.Join(" | ", tela.FindChildren("*", "", true, false).OfType<CharacterVisual>()
			.Select(v => $"{v.FolhaDoCorpo?.GetMeta("g480", "").AsString()} {v.PorteDeTeste:0.###}"));
		Prova(medidas == $"A41 {Menor482:0.###} | A41 1 | A41 {Maior482:0.###} | J41 1", $"T9.5 a tela de personagens: {medidas}");
		string[] cortados = [.. tela.FindChildren("*", "", true, false).OfType<CharacterVisual>().Where(v =>
		{
			(float topo, float pe) = Alturas482(v);
			return v.Position.Y + v.Scale.Y * topo < 0 || v.Position.Y + v.Scale.Y * pe > v.GetParent<Control>().Size.Y;
		}).Select(v => $"{v.PorteDeTeste:0.###}")];
		Prova(cortados.Length == 0, $"T9.9 os retratos cabem na moldura, da cabeca aos pes: {string.Join(" | ", cortados)}");
		await Foto("94-personagens");
		// o filho na hora de bebe: a carta mostra o bebe, e nao uma crianca vestida
		tela.Mostrar([Vaga("Bebe", "Saiyan", 0, Jandirus.Core.Races.Tamanho.Grande, "Kid Gohan") with { Bebe = true },
			Vaga("Crescido", "Saiyan", 1, Jandirus.Core.Races.Tamanho.Grande, "Kid Gohan")]);
		await Quadros(12);
		string dois = string.Join(" | ", tela.FindChildren("*", "", true, false).OfType<CharacterVisual>()
			.Select(v => $"{v.FolhaDoCorpo?.GetMeta("g480", "").AsString()} {v.PorteDeTeste:0.###}"));
		Prova(dois == " 1 | J41 1", $"T9.10 a carta do bebe e a de quem ja cresceu: {dois}");
		string[] idades = [.. tela.FindChildren("*", "", true, false).OfType<Label>().Select(l => l.Text).Where(x => x.Contains(" ano"))];
		Prova(idades is ["Saiyan  ·  0 anos", "Saiyan  ·  1 ano"], $"T9.11 a idade escrita na carta: {string.Join(" | ", idades)}");
		await Foto("94-personagens-bebe");
		// o cabelo branco de quem passou do auge da raca, como no mundo
		tela.Mostrar([Vaga("Adulto", "Saiyan", 80, Jandirus.Core.Races.Tamanho.Medio, "Goku"), Vaga("Velho", "Saiyan", 81, Jandirus.Core.Races.Tamanho.Medio, "Goku")]);
		await Quadros(12);
		CharacterVisual[] pares = [.. tela.FindChildren("*", "", true, false).OfType<CharacterVisual>()];
		var cinza = new Appearance { Cabelo = "Goku", CabeloDeVelho = true };
		var modelo = new CharacterVisual();
		tela.AddChild(modelo);
		modelo.Vestir(VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json")), cinza, "Saiyan", "Male");
		Prova(pares.Length == 2 && !Equals(pares[0].TintaDoCabeloDeTeste, modelo.TintaDoCabeloDeTeste)
			&& Equals(pares[1].TintaDoCabeloDeTeste, modelo.TintaDoCabeloDeTeste),
			$"T9.12 a carta de quem passou do auge tem o cabelo branco: {string.Join(" | ", pares.Select(p => p.TintaDoCabeloDeTeste))}");
		await Foto("94-personagens-velho");
		tela.QueueFree();
		await Quadros(4);
	}
}
#endif
