using System.Globalization;
using System.Text.RegularExpressions;
using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.Skills;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// `--escolhatecnicateste` -- A JANELA DE ESCOLHA DAS SKILLS (2026-12-07, o pedido 312). O dono: "Telepathy e outras skills como na
/// imagem n estao funcionando como deveriam". Ver `GameServer.EscolhaDeTecnica.cs`.
///
/// ============================ O QUE ELA AFIRMA, E COMO ============================
/// Pelo caminho de producao (`UsarHabilidade`, e o `FioDaHabilidade` que o `case` do `C2S.Habilidade` le), no palco do catalogo (o
/// `Varredor` que sabe tudo e o `Boneco` colado nele; `CenaDoCatalogo` / `LimparTudoDoCatalogo`). A janela e ouvida na
/// `EscutaDaEscolha`, a fala na `EscutaDeAvisos` e o que chega a outro corpo na `EscutaDeEntregas`. O Boneco conta como mente pela
/// `MentesDoPalcoDeTeste` (corpo forjado nao tem Peer).
///   1. O FIO: o id de 256 do `C2S.Habilidade`, a janela nova (`S2C.EscolhaDaTecnica`) e o verbo da tela de destinos.
///   2. TELEPATHY: a lista vira janela, o `#id` do botao chega, a mente escondida nao se le pelo id.
///   3. OBSERVE, STUDY_OTHER E INSTANT_TRANSMISSION: a janela manda `#id`, e o `#id` age (e nao conta quem se esconde).
///   4. OS VALORES: Expand_Body, DirectSSJ (em pt-BR), Magic_Words, Restore_Youth, Focus_Skill e Write_Teachings.
///   5. A VARREDURA: nenhum primeiro aperto de verbo vivo manda DIGITAR (com o defeito do chat ligado, ela reprova), nenhuma descricao
///      ensina a digitar, e todo texto novo que a bancada ouviu tem ingles no dicionario do disco (com o nome e a fala CRUS).
///   6. O CALADO (o fecho, 2026-12-08): o mute do admin vale na mensagem da Telepathy e na frase gravada, que a janela tornou clicaveis.
/// Cada regua imprime `[esctec] OK|FALHA <rotulo>`; a ultima linha e o placar, que o lancador espera.
///
///     Godot --headless --server --port 13318 --escolhatecnicateste
/// ==================================================================================
/// </summary>
public partial class GameServer
{
	private int _escTecOk, _escTecFalhou;

	/// <summary>Os textos de jogador que a bancada ouviu nas familias 2 a 4 (a familia 5 confere o ingles deles).</summary>
	private readonly List<string> _escTecTextos = [];

	private void AfirmarEscTec(string rotulo, bool passou, string detalhe = "")
	{
		if (passou) { _escTecOk++; GD.Print($"[esctec] OK {rotulo}"); return; }
		_escTecFalhou++;
		GD.PrintErr($"[esctec] FALHA {rotulo}   {detalhe}");
	}

	public void RodarBancadaDaEscolhaDeTecnica()
	{
		_escTecOk = _escTecFalhou = 0;
		_escTecTextos.Clear();
		_pjProximoCorredor = 8;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		GD.Print("[esctec] ================ A JANELA DE ESCOLHA DAS SKILLS ================");

		List<(int Quem, EscolhaDeTecnica Escolha)>? escolhaAntes = EscutaDaEscolha;
		List<(int Para, string Autor, string Texto)>? entregasAntes = EscutaDeEntregas;
		HashSet<int>? mentesAntes = MentesDoPalcoDeTeste;
		EscutaDaEscolha = [];
		EscutaDeEntregas = [];
		MentesDoPalcoDeTeste = [];
		try
		{
			AfirmarEscTec("(montagem) a zona da bancada tem colisao carregada", _pjMapa != null);
			OFioEscTec();
			ATelepatiaEscTec();
			OsAlvosPeloIdEscTec();
			OsValoresEscTec();
			AVarreduraEscTec();
			OCaladoEscTec();
		}
		catch (Exception e)
		{
			_escTecFalhou++;
			GD.PrintErr($"[esctec] FALHA a bancada rodou inteira   {e}");
		}
		finally
		{
			KaiKaiListaNoChatDeTeste = false;
			LimparTudoDoCatalogo();
			EscutaDaEscolha = escolhaAntes;
			EscutaDeEntregas = entregasAntes;
			MentesDoPalcoDeTeste = mentesAntes;
			// O PLACAR E A ULTIMA LINHA, e e ela que o lancador espera.
			GD.Print($"[esctec] ===== {_escTecOk} passaram, {_escTecFalhou} falharam");
		}
	}

	// =====================================================================
	// A INFRAESTRUTURA
	// =====================================================================
	/// <summary>Aperta pelo funil de producao com as escutas da janela e das entregas zeradas antes; devolve o que o servidor disse.</summary>
	private List<string> ApertarEscTec(ServerPlayer pl, string id)
	{
		EscutaDaEscolha!.Clear();
		EscutaDeEntregas!.Clear();
		return ApertarEOuvir(pl, id);
	}

	/// <summary>A ultima janela que foi pra este corpo (nula = nenhuma).</summary>
	private static EscolhaDeTecnica? JanelaEscTec(ServerPlayer pl) =>
		EscutaDaEscolha?.FindLast(x => x.Quem == pl.Id).Escolha;

	/// <summary>O que chegou a este corpo (a telepatia chega como aviso dele).</summary>
	private static bool ChegouEscTec(ServerPlayer pl, string trecho) =>
		EscutaDeEntregas?.Exists(e => e.Para == pl.Id && e.Texto.Contains(trecho, StringComparison.Ordinal)) == true;

	/// <summary>A janela numa linha (o rodape das reguas vermelhas).</summary>
	private static string EmTextoEscTec(EscolhaDeTecnica? e) =>
		e == null ? "sem janela"
		: $"{e.Verbo} '{e.Titulo}' direta={e.Direta} | "
		  + string.Join(" | ", e.Opcoes.Select(o => $"{o.Rotulo} -> {o.Pedido} ({o.Valor}, '{o.Detalhe}')"));

	/// <summary>Guarda os textos de jogador da janela pra familia 5 (os crus sao nome ou frase do jogador: nao se traduzem).</summary>
	private void ColherEscTec(EscolhaDeTecnica? e, bool rotulos = true)
	{
		if (e == null) return;
		_escTecTextos.Add(e.Titulo);
		if (e.Subtitulo.Length > 0) _escTecTextos.Add(e.Subtitulo);
		foreach (OpcaoDeTecnica o in e.Opcoes)
		{
			if (rotulos && !o.RotuloCru) _escTecTextos.Add(o.Rotulo);
			if (!o.DetalheCru && o.Detalhe.Length > 0) _escTecTextos.Add(o.Detalhe);
			if (o.Pergunta.Length > 0) _escTecTextos.Add(o.Pergunta);
		}
	}

	/// <summary>Guarda as falas que apontam a janela (as linhas novas do pedido) pra familia 5.</summary>
	private void ColherFalasEscTec(List<string> falas) =>
		_escTecTextos.AddRange(falas.Where(f => f.Contains("janela", StringComparison.Ordinal)));

	private static string LetrasEscTec(int n) => string.Concat(Enumerable.Range(0, n).Select(i => (char)('a' + i % 26)));

	// =====================================================================
	// 1) O FIO
	// =====================================================================
	private void OFioEscTec()
	{
		GD.Print("[esctec] -- 1) O FIO: o id de 256, a janela nova e o verbo da tela de destinos");

		string id200 = "Telepathy:#7:" + LetrasEscTec(187);
		var w = new NetDataWriter();
		FioDaHabilidade.Escrever(w, id200);
		string volta = FioDaHabilidade.Ler(new NetDataReader(w.CopyData()));
		AfirmarEscTec("E1. o id de 200 letras do C2S.Habilidade volta inteiro", volta == id200, $"{volta.Length} letras");

		string id300 = LetrasEscTec(300);
		w = new NetDataWriter();
		FioDaHabilidade.Escrever(w, id300);
		volta = FioDaHabilidade.Ler(new NetDataReader(w.CopyData()));
		AfirmarEscTec("E2. o id de 300 letras volta CORTADO em 256 e nao vazio", volta.Length == 256 && id300.StartsWith(volta, StringComparison.Ordinal),
				   $"{volta.Length} letras");

		var janela = new EscolhaDeTecnica("Telepathy", "Telepatia", "sub", true,
		[
			OpcaoDeTecnica.ComTexto("Boneco", "detalhe", "Telepathy:#9:", "o que dizer?", "inicial", rotuloCru: true),
			OpcaoDeTecnica.ComNumero("Idade", "Restore_Youth:", "a que idade?", 0, 25),
			OpcaoDeTecnica.Simples("Relaxar", "frase do jogador", "Expand_Body:0", detalheCru: true),
		]);
		EscolhaDeTecnica lida = IdaEVoltaEscTec(janela);
		AfirmarEscTec("E3. a janela vai e volta igual campo a campo (Texto, Numero e Simples, com os crus)",
				   lida.Verbo == janela.Verbo && lida.Titulo == janela.Titulo && lida.Subtitulo == janela.Subtitulo && lida.Direta == janela.Direta
				   && lida.Opcoes.SequenceEqual(janela.Opcoes), EmTextoEscTec(lida));

		var quarenta = new EscolhaDeTecnica("Observe", "Observar", "", false,
			[.. Enumerable.Range(1, 40).Select(i => OpcaoDeTecnica.Simples("Mente " + i, "", "Observe:#" + i, rotuloCru: true))]);
		lida = IdaEVoltaEscTec(quarenta);
		AfirmarEscTec("E3b. quarenta opcoes vao e voltam (a contagem e ushort)",
				   lida.Opcoes.Count == 40 && lida.Opcoes.SequenceEqual(quarenta.Opcoes), $"{lida.Opcoes.Count} opcoes");

		var comprida = new EscolhaDeTecnica("Magic_Words", "Palavras Magicas", "", false,
		[
			OpcaoDeTecnica.Simples(LetrasEscTec(300), "", "Phrase_1"),
			OpcaoDeTecnica.Simples("Dizer a frase 2", "x", "Phrase_2"),
		]);
		lida = IdaEVoltaEscTec(comprida);
		AfirmarEscTec("E4. o rotulo de 300 letras volta cortado em 256, e a opcao seguinte le certa (o fio nao desalinha)",
				   lida.Opcoes.Count == 2 && lida.Opcoes[0].Rotulo == LetrasEscTec(256) && lida.Opcoes[1] == comprida.Opcoes[1], EmTextoEscTec(lida));

		w = new NetDataWriter();
		FioDoKaiKai.Escrever(w, "Devil_Bringer", [new DestinoDoKaiKai("Namek", "Namek", false, false)]);
		List<DestinoDoKaiKai> destinos = FioDoKaiKai.Ler(new NetDataReader(w.CopyData()), out string verbo);
		AfirmarEscTec("E5. a tela de destinos leva o VERBO (Devil_Bringer) junto com a lista",
				   verbo == "Devil_Bringer" && destinos.Count == 1 && destinos[0].Chave == "Namek", $"verbo '{verbo}', {destinos.Count} destino(s)");

		(ServerPlayer a, ServerPlayer d) = CenaDoCatalogo();
		MentesDoPalcoDeTeste!.Add(d.Id);
		_prontoTelepatiaG4.Remove(a.Id);
		string longa = LetrasEscTec(180);
		w = new NetDataWriter();
		FioDaHabilidade.Escrever(w, "Telepathy:#" + d.Id + ":" + longa);
		EscutaDeEntregas!.Clear();
		List<string> falas = Ouvir(() => UsarHabilidade(a, FioDaHabilidade.Ler(new NetDataReader(w.CopyData()))));
		AfirmarEscTec("E6. pelo fio do C2S.Habilidade (o FioDaHabilidade que o case le), a telepatia de 180 letras chega INTEIRA ao alvo",
				   ChegouEscTec(d, longa), Ultimos(falas));
		LimparCenaEscTec();
	}

	private static EscolhaDeTecnica IdaEVoltaEscTec(EscolhaDeTecnica e)
	{
		var w = new NetDataWriter();
		FioDaEscolha.Escrever(w, e);
		return FioDaEscolha.Ler(new NetDataReader(w.CopyData()));
	}

	private void LimparCenaEscTec()
	{
		LimparTudoDoCatalogo();
		MentesDoPalcoDeTeste!.Clear();
	}

	// =====================================================================
	// 2) TELEPATHY
	// =====================================================================
	private void ATelepatiaEscTec()
	{
		GD.Print("[esctec] -- 2) TELEPATHY: a lista vira janela, e o #id do botao chega");

		(ServerPlayer a, ServerPlayer d) = CenaDoCatalogo();
		MentesDoPalcoDeTeste!.Add(d.Id);

		List<string> falas = ApertarEscTec(a, "Telepathy");
		EscolhaDeTecnica? j = JanelaEscTec(a);
		AfirmarEscTec("E7. o aperto nu manda a janela da Telepatia com o Boneco (nome cru, pedido #id, pede texto)",
				   j is { Verbo: "Telepathy", Direta: false, Opcoes.Count: 1 } && j.Opcoes[0].Rotulo == "Boneco" && j.Opcoes[0].RotuloCru
				   && j.Opcoes[0].Pedido == "Telepathy:#" + d.Id + ":" && j.Opcoes[0].Valor == ValorDaOpcao.Texto, EmTextoEscTec(j));
		AfirmarEscTec("E8. ...e fala quantas mentes e onde escolher, e NAO manda digitar Telepathy",
				   Disse(falas, "voc\u00ea alcanca 1 mente") && Disse(falas, "escolha na janela de Telepatia.") && !Disse(falas, "Telepathy:"),
				   Ultimos(falas));
		ColherEscTec(j);
		ColherFalasEscTec(falas);

		_prontoTelepatiaG4.Remove(a.Id);
		falas = ApertarEscTec(a, "Telepathy:#" + d.Id + ":oi de longe");
		AfirmarEscTec("E9. o pedido do botao (#id e a mensagem) chega na mente do Boneco", ChegouEscTec(d, "diz na sua mente, 'oi de longe'"), Ultimos(falas));

		_prontoTelepatiaG4.Remove(a.Id);
		falas = ApertarEscTec(a, "Telepathy:#" + d.Id);
		j = JanelaEscTec(a);
		AfirmarEscTec("E10. o #id sem mensagem abre a janela DIRETA (so a caixa do Boneco), e nao manda digitar",
				   j is { Verbo: "Telepathy", Direta: true, Opcoes.Count: 1 } && j.Opcoes[0].Pedido == "Telepathy:#" + d.Id + ":"
				   && Disse(falas, "Escreva na janela de Telepatia.") && !Disse(falas, "Telepathy:"), $"{EmTextoEscTec(j)} | {Ultimos(falas)}");
		ColherFalasEscTec(falas);

		_prontoTelepatiaG4.Remove(a.Id);
		falas = ApertarEscTec(a, "Telepathy:#999999:oi");
		AfirmarEscTec("E11. um #id que nao existe recusa (nao acho essa mente) e nada chega a ninguem",
				   Disse(falas, "n\u00e3o acho essa mente agora.") && EscutaDeEntregas!.TrueForAll(e => e.Para == a.Id), Ultimos(falas));
		_escTecTextos.Add("n\u00e3o acho essa mente agora.");

		ServerPlayer sombra = Forjar("Sombra", d.Pos + new Vec2(2 * ZoneCollision.TileSize, 0), bp: 5_000);
		sombra.Ficha.isconcealed = true;
		MentesDoPalcoDeTeste!.Add(sombra.Id);
		_prontoTelepatiaG4.Remove(a.Id);
		falas = ApertarEscTec(a, "Telepathy:#" + sombra.Id + ":oi");
		AfirmarEscTec("E11b. o #id de quem se esconde recusa SEM dizer o nome, e nao chega",
				   Disse(falas, "n\u00e3o acho essa mente agora.") && !Disse(falas, "Sombra") && !ChegouEscTec(sombra, "oi"), Ultimos(falas));

		_prontoTelepatiaG4.Remove(a.Id);
		falas = ApertarEscTec(a, "Telepathy:Boneco:oi pelo nome");
		AfirmarEscTec("E12. o nome digitado continua chegando", ChegouEscTec(d, "diz na sua mente, 'oi pelo nome'"), Ultimos(falas));
		LimparCenaEscTec();
	}

	// =====================================================================
	// 3) OBSERVE, STUDY_OTHER E INSTANT_TRANSMISSION
	// =====================================================================
	private void OsAlvosPeloIdEscTec()
	{
		GD.Print("[esctec] -- 3) OBSERVE, STUDY_OTHER E INSTANT_TRANSMISSION: a janela manda #id, e o #id age");

		(ServerPlayer a, ServerPlayer d) = CenaDoCatalogo();
		MentesDoPalcoDeTeste!.Add(d.Id);

		List<string> falas = ApertarEscTec(a, "Observe");
		EscolhaDeTecnica? j = JanelaEscTec(a);
		bool janelaCerta = j is { Verbo: "Observe", Opcoes.Count: 1 } && j.Opcoes[0].Pedido == "Observe:#" + d.Id && j.Opcoes[0].RotuloCru;
		ColherEscTec(j);
		ColherFalasEscTec(falas);
		List<string> falas2 = ApertarEscTec(a, "Observe:#" + d.Id);
		AfirmarEscTec("E13. Observe nu manda a janela com o Boneco (Observe #id), e o #id projeta a mente",
				   janelaCerta && a.Ficha.observingnow > 0 && Disse(falas, "energias que voce consegue seguir") && !Disse(falas, "Observe:")
				   && Disse(falas2, "voce projeta a mente ate Boneco"), $"{EmTextoEscTec(j)} | {Ultimos(falas)} | {Ultimos(falas2)}");

		falas = ApertarEscTec(a, "Observe:#" + a.Id);
		bool soltou = a.Ficha.observingnow == 0;
		falas2 = ApertarEscTec(a, "Observe:#" + a.Id);
		AfirmarEscTec("E13c. o proprio #id e o proprio nome -- solta a projecao, e de novo so lista (nao se observa)",
				   soltou && a.Ficha.observingnow == 0 && JanelaEscTec(a) is { Verbo: "Observe" }, $"{Ultimos(falas)} | {Ultimos(falas2)}");

		d.Ficha.isconcealed = true;
		falas = ApertarEscTec(a, "Observe:#" + d.Id);
		falas2 = ApertarEscTec(a, "Observe:#999999");
		d.Ficha.isconcealed = false;
		AfirmarEscTec("E13d. pelo #id, quem se esconde e quem nao existe recebem a MESMA recusa (um cliente mexido nao conta os escondidos)",
				   falas.Count > 0 && Ultimos(falas) == Ultimos(falas2) && !Disse(falas2, "#999999") && a.Ficha.observingnow == 0,
				   $"{Ultimos(falas)} | {Ultimos(falas2)}");

		a.AlvoId = 0;
		falas = ApertarEscTec(a, "Study_Other");
		j = JanelaEscTec(a);
		janelaCerta = j is { Verbo: "Study_Other", Opcoes.Count: 1 } && j.Opcoes[0].Pedido == "Study_Other:#" + d.Id;
		ColherEscTec(j);
		ColherFalasEscTec(falas);
		falas2 = ApertarEscTec(a, "Study_Other:#" + d.Id);
		AfirmarEscTec("E14. Study_Other nu (sem marcado) manda a janela com o Boneco, e o #id comeca o estudo",
				   janelaCerta && _estudoG13.TryGetValue(a.Id, out string? estudado) && estudado == "Boneco" && !Disse(falas, "Study_Other:"),
				   $"{EmTextoEscTec(j)} | {Ultimos(falas)} | {Ultimos(falas2)}");
		LimparCenaEscTec();

		Vec2 chao = CorredorLivre(30);
		ServerPlayer yd = ForjarComSkills("Yardrat", chao, 1_000, [PathShunkanG11T], efeitosDeSkill: true);
		yd.Race = yd.Ficha.Race = "Yardrat";
		EfeitosDeSkill.Aplicar(yd.Ficha, _skills!, yd.Livro!.Aprendidas, yd.Livro.Escolhas);
		ServerPlayer farol = Forjar("Farol", chao + new Vec2(20 * ZoneCollision.TileSize, 0), bp: 5_000);
		farol.Conta = "esctec_farol";   // assinatura propria (os forjados partilham a conta da bancada)
		falas = ApertarEscTec(yd, "Instant_Transmission");
		j = JanelaEscTec(yd);
		OpcaoDeTecnica? doFarol = j?.Opcoes.Find(o => o.Pedido == "Instant_Transmission:#" + farol.Id);
		ColherEscTec(j);
		falas2 = ApertarEscTec(yd, "Instant_Transmission:#" + farol.Id);
		AfirmarEscTec("E15. Instant_Transmission nu manda a janela (#id, a razao de poder), o chat continua listando, e o #id concentra",
				   doFarol is { RotuloCru: true } pelaJanela && pelaJanela.Detalhe.Contains("x o seu poder", StringComparison.Ordinal)
				   && Disse(falas, "assinaturas de Ki ao alcance") && Disse(falas, "parece ter") && !Disse(falas, "Instant_Transmission:")
				   && _transmissaoG11.ContainsKey(yd.Id), $"{EmTextoEscTec(j)} | {Ultimos(falas)} | {Ultimos(falas2)}");
		_transmissaoG11.Remove(yd.Id);
		LimparCenaEscTec();
	}

	// =====================================================================
	// 4) OS VALORES
	// =====================================================================
	private void OsValoresEscTec()
	{
		GD.Print("[esctec] -- 4) OS VALORES: grau, forma, frase, idade, foco e escrita pela janela");

		(ServerPlayer a, ServerPlayer _) = CenaDoCatalogo();
		List<string> falas = ApertarEscTec(a, "Expand_Body");
		EscolhaDeTecnica? j = JanelaEscTec(a);
		string? linha1 = falas.Find(f => f.StartsWith("  1: ", StringComparison.Ordinal));
		AfirmarEscTec("E16. Expand_Body nu manda os graus 1 a 3 e o Relaxar, com o custo do chat no detalhe",
				   j is { Verbo: "Expand_Body", Opcoes.Count: 4 } && j.Opcoes[0].Pedido == "Expand_Body:1" && j.Opcoes[2].Pedido == "Expand_Body:3"
				   && j.Opcoes[3].Pedido == "Expand_Body:0" && linha1 != null && j.Opcoes[0].Detalhe == linha1[5..] && !Disse(falas, "Expand_Body:"),
				   $"{EmTextoEscTec(j)} | {Ultimos(falas)}");
		ColherEscTec(j);
		ColherFalasEscTec(falas);
		LimparCenaEscTec();

		(a, _) = CenaDoCatalogo();
		a.Forma.Liberar("grade2");
		a.Forma.Liberar(Catalogo.IdGrade3);
		CultureInfo culturaAntes = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
		try { falas = ApertarEscTec(a, "DirectSSJ"); }
		finally { CultureInfo.CurrentCulture = culturaAntes; }
		j = JanelaEscTec(a);
		string grade3 = Catalogo.NomeDe(Catalogo.Def(Catalogo.IdGrade3), a.Forma.Maestria);
		AfirmarEscTec("E17. DirectSSJ nu (Grade 2 e 3 despertados, em pt-BR) manda a base e UMA opcao 1.5, invariante, rotulada pelo Grade 3",
				   j is { Verbo: "DirectSSJ", Opcoes.Count: 2 } && j.Opcoes[0].Pedido == "DirectSSJ:0" && j.Opcoes[1].Pedido == "DirectSSJ:1.5"
				   && j.Opcoes[1].Rotulo == grade3 && !Disse(falas, "DirectSSJ:"), $"{EmTextoEscTec(j)} | {Ultimos(falas)}");
		ColherEscTec(j, rotulos: false);
		ColherFalasEscTec(falas);
		LimparCenaEscTec();

		(a, _) = CenaDoCatalogo();
		UsarHabilidade(a, "Magic_Words:2:abre-te sesamo");
		falas = ApertarEscTec(a, "Magic_Words");
		j = JanelaEscTec(a);
		OpcaoDeTecnica? gravar2 = j?.Opcoes.Find(o => o.Pedido == "Magic_Words:2:");
		OpcaoDeTecnica? dizer2 = j?.Opcoes.Find(o => o.Pedido == "Phrase_2");
		AfirmarEscTec("E18. Magic_Words nu manda as dez Gravar e a Dizer da frase gravada (a caixa vem com a frase)",
				   j is { Verbo: "Magic_Words", Opcoes.Count: 11 } && gravar2 is { Valor: ValorDaOpcao.Texto, Inicial: "abre-te sesamo" }
				   && dizer2 is { Detalhe: "abre-te sesamo", DetalheCru: true } && !Disse(falas, "Magic_Words:") && !Disse(falas, "Phrase_"),
				   $"{EmTextoEscTec(j)} | {Ultimos(falas)}");
		ColherEscTec(j);
		string frase = LetrasEscTec(200);
		falas = ApertarEscTec(a, "Magic_Words:3:" + frase);
		AfirmarEscTec("E18b. ...e a frase de 200 letras grava inteira", FrasesDeG4(a.Id)[2] == frase, Ultimos(falas));
		LimparCenaEscTec();

		(a, _) = CenaDoCatalogo();
		falas = ApertarEscTec(a, "Restore_Youth");
		j = JanelaEscTec(a);
		AfirmarEscTec("E19. Restore_Youth com o marcado e sem idade manda a janela DIRETA de numero (0 a 25)",
				   j is { Verbo: "Restore_Youth", Direta: true, Opcoes.Count: 1 } && j.Opcoes[0] is { Valor: ValorDaOpcao.Numero, Min: 0 } idade
				   && idade.Max == IdadeMaximaDoDomG8 && idade.Pedido == "Restore_Youth:" && !Disse(falas, "Restore_Youth:"), $"{EmTextoEscTec(j)} | {Ultimos(falas)}");
		ColherEscTec(j);
		ColherFalasEscTec(falas);

		falas = ApertarEscTec(a, "Focus_Skill");
		j = JanelaEscTec(a);
		bool focoCerto = j is { Verbo: "Focus_Skill", Opcoes.Count: >= 2 } && j.Opcoes[^1].Pedido == "Focus_Skill:nenhuma"
						 && j.Opcoes[0].Pedido.StartsWith("Focus_Skill:", StringComparison.Ordinal) && !Disse(falas, "Focus_Skill:");
		ColherEscTec(j, rotulos: false);
		_escTecTextos.Add("nenhum foco");
		List<string> falas2 = j is { Opcoes.Count: > 0 } ? ApertarEscTec(a, j.Opcoes[0].Pedido) : [];
		AfirmarEscTec("E19b. Focus_Skill nu manda as skills da Mente e o nenhum foco, e o clique escolhe o foco",
				   focoCerto && _focoG13.ContainsKey(a.Id), $"{EmTextoEscTec(j)} | {Ultimos(falas)} | {Ultimos(falas2)}");

		falas = ApertarEscTec(a, "Write_Teachings");
		j = JanelaEscTec(a);
		bool obrasCertas = j is { Verbo: "Write_Teachings", Opcoes.Count: > 0 } && !Disse(falas, "Write_Teachings:");
		ColherEscTec(j, rotulos: false);
		if (j is { Opcoes.Count: > 0 }) ApertarEscTec(a, j.Opcoes[0].Pedido);
		bool comecou = _escritaG13.ContainsKey(a.Id);
		falas = ApertarEscTec(a, "Write_Teachings");
		j = JanelaEscTec(a);
		AfirmarEscTec("E19c. Write_Teachings com a obra em curso manda a janela do Parar de escrever, e nao manda digitar",
				   obrasCertas && comecou && j is { Verbo: "Write_Teachings", Opcoes.Count: 1 } && j.Opcoes[0].Pedido == "Write_Teachings:parar"
				   && !Disse(falas, "Write_Teachings:"), $"{EmTextoEscTec(j)} | {Ultimos(falas)}");
		ColherEscTec(j);
		_escritaG13.Remove(a.Id);
		LimparCenaEscTec();
	}

	// =====================================================================
	// 5) A VARREDURA
	// =====================================================================
	/// <summary>
	/// A FALA QUE MANDA DIGITAR: `Verbo:<...>`, `Use Verbo_...` e `Verbo_Composto:argumento`. O chat do port nao digita verbo (o texto
	/// vira fala): toda linha dessas e um botao que nao leva a lugar nenhum.
	/// </summary>
	private static readonly Regex MandaDigitarEscTec = new(@"\b[A-Z][A-Za-z]*(_[A-Za-z0-9]+)*:<|\bUse [A-Z][A-Za-z]*_|\b[A-Z][A-Za-z]*_[A-Za-z_]+:[a-z]");

	/// <summary>Aperta cada verbo nu numa cena NOVA do catalogo e devolve as falas que mandam digitar (`verbo -> fala`).</summary>
	private List<string> VarrerOsPrimeirosApertosEscTec(IEnumerable<string> verbos)
	{
		var achados = new List<string>();
		foreach (string id in verbos)
		{
			(ServerPlayer a, ServerPlayer _) = CenaDoCatalogo();
			List<string> falas = Ouvir(() =>
			{
				try { UsarHabilidade(a, id); }
				catch (Exception e) { GD.Print($"[esctec]    ({id} estourou: {e.GetType().Name} -- quem mede e a --catalogoteste)"); }
			});
			LimparTudoDoCatalogo();
			foreach (string f in falas)
				if (MandaDigitarEscTec.IsMatch(f)) achados.Add($"{id} -> {f}");
		}
		return achados;
	}

	private void AVarreduraEscTec()
	{
		GD.Print("[esctec] -- 5) A VARREDURA: nenhum primeiro aperto manda digitar, nenhuma descricao ensina, todo texto novo tem ingles");

		List<string> vivos = [.. Tecnicas.Vivas.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)];
		List<string> achados = VarrerOsPrimeirosApertosEscTec(vivos);
		AfirmarEscTec($"E20. nenhum dos {vivos.Count} verbos vivos manda DIGITAR no primeiro aperto", vivos.Count > 60 && achados.Count == 0,
				   string.Join(" | ", achados));

		KaiKaiListaNoChatDeTeste = true;
		try { achados = VarrerOsPrimeirosApertosEscTec(["Kai_Kai"]); }
		finally { KaiKaiListaNoChatDeTeste = false; }
		AfirmarEscTec("E20b. (defeito injetado -- o Kai Kai lista no chat) a varredura reprova", achados.Count > 0, "a varredura nao viu o defeito");

		var ids = new HashSet<string>(Tecnicas.Todas.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
		var ensina = new Regex(@"\b(" + string.Join("|", ids.Select(Regex.Escape)) + @"):\S");
		List<string> descricoes = [.. Tecnicas.Todas.Where(t => t.Modo != Modo.NaoPortada && ensina.IsMatch(t.Desc)).Select(t => t.Id)];
		AfirmarEscTec("E21. nenhuma descricao de tecnica ensina a digitar Verbo e argumento", ids.Count > 60 && descricoes.Count == 0,
				   string.Join(" | ", descricoes));

		var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
		List<string> semIngles = [.. _escTecTextos.Distinct().Where(t => ingles.Traduzir(t) == t && ingles.ParecePortugues(t))];
		AfirmarEscTec($"E22. os {_escTecTextos.Distinct().Count()} textos novos que a bancada ouviu tem ingles no dicionario do disco",
				   _escTecTextos.Count > 20 && semIngles.Count == 0, string.Join(" | ", semIngles));

		// OS PEDACOS CRUS (`{n!}` no json): o nome de gente e o que o jogador escreveu chegam como estao no cliente em ingles. "Fechar" tem
		// linha propria no dicionario ("Close"): um pedaco traduzivel viraria "Close". A linha tem de existir (o ingles muda o resto).
		string[] crus =
		[
			"Fechar diz na sua mente, 'Fechar'",
			"voc\u00ea diz na mente de Fechar, 'Fechar'",
			"frase 1 gravada: 'Fechar'.",
			"o que dizer na mente de Fechar?",
			"e o que voc\u00ea quer dizer a Fechar? Escreva na janela de Telepatia.",
			"energias que voce consegue seguir: Fechar.",
			"da pra estudar: Fechar.",
		];
		List<string> mexidos = [.. crus.Select(pt => (Pt: pt, En: ingles.Traduzir(pt)))
			.Where(x => x.En == x.Pt || x.En.Contains("Close", StringComparison.Ordinal) || x.En.Split("Fechar").Length != x.Pt.Split("Fechar").Length)
			.Select(x => $"{x.Pt} -> {x.En}")];
		AfirmarEscTec($"E22b. o nome de gente e o texto do jogador vao CRUS nas {crus.Length} linhas da mente, da frase e das listas",
				   mexidos.Count == 0, string.Join(" | ", mexidos));

		// (2026-12-08, o pedido 312, depois das rodadas `cb3`/`cb4` do ciclo 2) AS FRASES QUE O MOLDE GENERICO ENGOLIRIA: sem a linha
		// propria no dicionario, as duas saem pelo molde "escolha na janela de {0}." meio em portugues ("choose in the Study Other, ou
		// marque alguem com duplo clique window.") -- diferentes do texto, e a E22, que so acusa o que volta igual, nao as ve.
		(string Pt, string En)[] engolidas =
		[
			("escolha na janela de Estudar Outro, ou marque alguem com duplo clique.",
			 "choose in the Study Other window, or mark someone with a double-click."),
			(string.Format("a que idade? Escolha na janela de Restaurar a Juventude (0 a {0}).", IdadeMaximaDoDomG8),
			 string.Format("to what age? Choose in the Restore Youth window (0 to {0}).", IdadeMaximaDoDomG8)),
		];
		List<string> meias = [.. engolidas.Where(f => !_escTecTextos.Contains(f.Pt) || ingles.Traduzir(f.Pt) != f.En)
			.Select(f => $"{f.Pt} -> {(_escTecTextos.Contains(f.Pt) ? ingles.Traduzir(f.Pt) : "(a bancada nao ouviu)")}")];
		AfirmarEscTec("E22c. as duas frases da janela que o molde generico engoliria (Estudar Outro, Restaurar a Juventude) saem com o ingles "
				   + "delas", meias.Count == 0, string.Join(" | ", meias));
	}

	// =====================================================================
	// 6) O CALADO
	// =====================================================================
	/// <summary>
	/// O MUTE DO ADMIN vale na mente e na frase gravada: a janela deu caminho de clique aos dois, e a regra deles e a da fala (o `case
	/// C2S.Chat` recusa o calado com a mesma frase). A conta propria e a marca no `_calados` saem no fim, deu certo ou nao.
	/// </summary>
	private void OCaladoEscTec()
	{
		GD.Print("[esctec] -- 6) O CALADO: o mute do admin vale na telepatia e na frase gravada");

		(ServerPlayer a, ServerPlayer d) = CenaDoCatalogo();
		MentesDoPalcoDeTeste!.Add(d.Id);
		a.Conta = "esctec_calado";   // conta propria (os forjados partilham a conta da bancada)
		_calados.Add(a.Conta);
		try
		{
			_prontoTelepatiaG4.Remove(a.Id);
			List<string> falas = ApertarEscTec(a, "Telepathy:#" + d.Id + ":oi calado");
			AfirmarEscTec("E23. o calado pelo admin nao fala na mente -- a recusa da fala, e nada chega ao Boneco",
					   Disse(falas, "voc\u00ea est\u00e1 silenciado.") && !ChegouEscTec(d, "oi calado"), Ultimos(falas));

			UsarHabilidade(a, "Magic_Words:1:frase do calado");
			falas = ApertarEscTec(a, "Phrase_1");
			bool calou = Disse(falas, "voc\u00ea est\u00e1 silenciado.")
						 && !EscutaDeEntregas!.Exists(e => e.Texto.Contains("frase do calado", StringComparison.Ordinal));
			_calados.Remove(a.Conta);
			List<string> falas2 = ApertarEscTec(a, "Phrase_1");
			AfirmarEscTec("E23b. ...nem diz a frase gravada; solto o mute, a mesma frase chega ao Boneco",
					   calou && ChegouEscTec(d, "frase do calado"), $"{Ultimos(falas)} | {Ultimos(falas2)}");
		}
		finally
		{
			_calados.Remove(a.Conta);
			LimparCenaEscTec();
		}
	}
}
