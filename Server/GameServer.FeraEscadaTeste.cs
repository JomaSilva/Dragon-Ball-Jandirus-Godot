using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.Races;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--feraescadateste` -- A FERA E A ESCADA (2026-12-06, o pedido 301). O dono: *"tem um bug com lssj , ao virar oozaru e virar ssj
/// type c o personagem volta pra base e staca os buffs do oozaru com ssj type c, isso aconteceu com lendario primal, mas pode acontecer com
/// lssj normal tb, cheque ambos, outras formas podem fazer isso acontecer teste tb e corrija tudo"*.
///
/// O Oozaru e um estado ao lado da escada (`ServerPlayer.Oozaru`): o corpo vira macaco com a escada na base. O que esta bancada mede e
/// cada caminho que sobe a escada com a fera de pe -- o C duplo e a tecla de forma pelo fio (Saiyajin comum, Lendario e Lendario Primal),
/// o Dourado, o pedido do cerebro (`Transformar`), o atalho `DirectSSJ`, o chefe de roteiro que ganha forma pelo dano, a raiva que desperta
/// forma (o plano dela fica, a forma espera a fera cair) -- e os outros dois lugares em que os numeros da fera se somavam aos de outra
/// coisa: a Forma Gigante (o mesmo campo `giantFormbuff`) e a ficha gravada de quem sai do jogo de macaco, com as duas fichas velhas que o
/// login cura. O ritual dos cinco Saiyajins sobre um macaco e da `--g11teste` (13i).
///
/// O jogador entra pela porta (`ClienteCruDeTeste`): o C e a tecla sao os pacotes que o cliente manda.
///
///     Godot --headless --server --port 10880 --feraescadateste
/// </summary>
public sealed partial class GameServer
{
	private const string ContaDaBancadaDaFeraEscada = "bancada_feraescada";

	/// <summary>O comeco da frase que a subida recusada diz (a frase inteira e do `FeraRecusaAForma`).</summary>
	private const string FraseDaFeraNaBancada = "o macaco gigante não se transforma";

	private bool _feRodando, _feJaRodou;
	private int _feOk, _feFalhou;

	private void AfirmarFe(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _feOk++; GD.Print($"[feraescada]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _feFalhou++; GD.PrintErr($"[feraescada]   FALHA {nome}   [{detalhe}]"); }
	}

	/// <summary>O que a fera e a escada escrevem no corpo: a forma, a fera, os dois multiplicadores de poder e as tres somas da fera.</summary>
	private readonly record struct RetratoFe(string Forma, FormaOozaru Fera, double Ssj, double Gigante, double Physoff, double Speed, double Tecnica)
	{
		public override string ToString() =>
			$"{Forma}/{Fera} ssjBuff {Ssj:0.###} giantFormbuff {Gigante:0.###} T {Physoff:0.###}/{Speed:0.###}/{Tecnica:0.###}";
	}

	private static RetratoFe FeRetrato(ServerPlayer pl) =>
		new(pl.Forma.Atual, pl.Oozaru, pl.Ficha.ssjBuff, pl.Ficha.giantFormbuff, pl.Ficha.Tphysoff, pl.Ficha.Tspeed, pl.Ficha.Ttechnique);

	/// <summary>Os mesmos numeros, com a folga da soma e da subtracao em ponto flutuante (a Forma Gigante soma 0,55 e devolve).</summary>
	private static bool FeIgual(RetratoFe a, RetratoFe b) =>
		a.Forma == b.Forma && a.Fera == b.Fera && Math.Abs(a.Ssj - b.Ssj) < 1e-9 && Math.Abs(a.Gigante - b.Gigante) < 1e-9
		&& Math.Abs(a.Physoff - b.Physoff) < 1e-9 && Math.Abs(a.Speed - b.Speed) < 1e-9 && Math.Abs(a.Tecnica - b.Tecnica) < 1e-9;

	public void RodarBancadaDaFeraEDaEscada(int porta)
	{
		if (_feRodando || _feJaRodou) return;
		_feRodando = _feJaRodou = true;
		_feOk = _feFalhou = 0;
		GD.Print("[feraescada] ================ A FERA E A ESCADA: DE MACACO NAO SE SOBE DE FORMA (dono, 2026-12-06, o pedido 301) ================");

		var cli = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli);
		try
		{
			ServerPlayer? pl = FeEntrar(mesa, cli);
			AfirmarFe("(montagem) o cliente entra pela porta como SAIYAJIN, e e jogador", pl != null && EhJogador(pl) && pl.Race == "Saiyan",
					  pl == null ? $"recusa: {cli.Recusa}" : pl.Race);
			if (pl == null) return;

			OGestoDentroDoMacaco(mesa, cli, pl, "F1", "o Saiyajin comum", "Normal", "Saiyan", "ssj1", "ssj1", "ssj2");
			OGestoDentroDoMacaco(mesa, cli, pl, "F2", "o Lendario", "Legendary", "Saiyan", "c_type", "wrathful", "c_type", "legendary");
			OGestoDentroDoMacaco(mesa, cli, pl, "F3", "o Lendario Primal", Oozaru.ClasseLegendaryPrimal, Oozaru.LinhagemPrimal, "primal_c_type",
								 "primal_c_type", "primal_legendary");
			AFraseDaRecusaTemIngles(mesa, cli, pl);
			ODouradoEAEscada(mesa, cli, pl);
			OCerebroEOAtalho(pl);
			AFormaGiganteEAFera(pl);
			OChefeDeRoteiroNaFera(pl);
			OMacacoQueSaiDoJogo(mesa, cli, pl);
		}
		catch (Exception e)
		{
			AfirmarFe("a bancada correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.PrintErr(e.ToString());
		}
		finally
		{
			EscutaDeAvisos = null;
			EscutaDeAnuncios = null;
			mesa.Fecha();
			if (_store != null)
				try
				{
					string caminho = System.IO.Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(ContaDaBancadaDaFeraEscada) + ".json");
					if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
				}
				catch (Exception e) { GD.PushWarning($"[feraescada] nao apaguei '{ContaDaBancadaDaFeraEscada}': {e.Message}"); }
			_feRodando = false;
			GD.Print($"[feraescada] ================ {_feOk} OK, {_feFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// F1 a F3) O C DUPLO E A TECLA DE FORMA, PELO FIO, DENTRO DO MACACO -- o relato do dono
	// =====================================================================
	private void OGestoDentroDoMacaco(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, ServerPlayer pl, string fam, string quem, string classe,
									   string linhagem, string daTecla, params string[] formas)
	{
		GD.Print($"[feraescada] -- {fam}) {quem} (classe {classe}): o C duplo e a tecla `{daTecla}` dentro do macaco gigante --");
		FeMontar(pl, classe, linhagem, formas);
		RetratoFe naBase = FeRetrato(pl);

		// a contraprova da montagem: fora do macaco os dois gestos sobem -- sem ela as reguas de baixo passariam com um corpo sem a forma
		FtC(mesa, cli, pl);
		string peloC = pl.Forma.Atual;
		FtABase(pl);
		FtTecla(mesa, cli, pl, daTecla);
		string pelaTecla = pl.Forma.Atual;
		FtABase(pl);
		AfirmarFe($"{fam}a. (contraprova da montagem) na base, fora do macaco, o C duplo sobe a escada e a tecla `{daTecla}` entra na forma",
				  peloC != Catalogo.IdBase && pelaTecla == daTecla, $"C -> {peloC}; tecla -> {pelaTecla}");

		var c = FeGestoNaFera(pl, FormaOozaru.Regular, () => FtC(mesa, cli, pl));
		AfirmarFe($"{fam}b. **DE MACACO O C DUPLO NAO SOBE**: a forma fica na base, a fera continua e os multiplicadores sao os de antes do gesto",
				  c.ComAsRedeas && c.Antes.Fera == FormaOozaru.Regular && c.Depois == c.Antes, $"antes {c.Antes} | depois {c.Depois}");
		AfirmarFe($"{fam}c. ...a recusa diz o motivo, e nada e anunciado a zona", FtDito(c.Ditos, FraseDaFeraNaBancada) && c.Anuncios == 0,
				  $"{FtJuntos(c.Ditos)} | anuncios de forma: {c.Anuncios}");

		var t = FeGestoNaFera(pl, FormaOozaru.Regular, () => FtTecla(mesa, cli, pl, daTecla));
		AfirmarFe($"{fam}d. **...NEM A TECLA `{daTecla}`**: a forma fica na base, a fera continua e os multiplicadores sao os de antes do gesto",
				  t.ComAsRedeas && t.Antes.Fera == FormaOozaru.Regular && t.Depois == t.Antes, $"antes {t.Antes} | depois {t.Depois}");
		AfirmarFe($"{fam}e. ...a recusa diz o motivo, e nada e anunciado a zona", FtDito(t.Ditos, FraseDaFeraNaBancada) && t.Anuncios == 0,
				  $"{FtJuntos(t.Ditos)} | anuncios de forma: {t.Anuncios}");

		FeSairDaFera(pl);
		AfirmarFe($"{fam}f. ...e, desfeita a fera, o corpo esta na base com os numeros de antes do macaco", FeIgual(FeRetrato(pl), naBase),
				  $"antes do macaco {naBase} | depois {FeRetrato(pl)}");

		// descer continua livre: o X dentro do macaco nao e recusado com a frase da subida (ele nao tem pra onde descer, e nao diz nada disso)
		var x = FeGestoNaFera(pl, FormaOozaru.Regular, () => FtC(mesa, cli, pl, subir: false));
		AfirmarFe($"{fam}g. o X dentro do macaco nao ouve a frase da subida, e a fera continua", !FtDito(x.Ditos, FraseDaFeraNaBancada)
				  && x.Depois.Fera == FormaOozaru.Regular && x.Depois.Forma == Catalogo.IdBase, $"depois {x.Depois} | {FtJuntos(x.Ditos)}");
		FeSairDaFera(pl);
	}

	/// <summary>A frase da recusa passa pelo tradutor do jogo, com o dicionario do disco: quem joga em ingles nao a le em portugues.</summary>
	private void AFraseDaRecusaTemIngles(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, ServerPlayer pl)
	{
		FeMontar(pl, "Normal", "Saiyan", "ssj1", "ssj2");
		var c = FeGestoNaFera(pl, FormaOozaru.Regular, () => FtC(mesa, cli, pl));
		FeSairDaFera(pl);
		var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
		string emIngles = string.Join(" | ", c.Ditos.Select(s => ingles.Traduzir(s)));
		AfirmarFe("F3h. A FRASE DA RECUSA TEM INGLES (o tradutor do jogo, com o dicionario do disco)",
				  emIngles.Contains("the giant ape can't transform: the beast has to wear off first.", StringComparison.Ordinal), emIngles);
	}

	// =====================================================================
	// F4) O DOURADO: A ESCADA POR CIMA APAGAVA OS 18x, E UM `AplicarForma` DE FORA TAMBEM
	// =====================================================================
	private void ODouradoEAEscada(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, ServerPlayer pl)
	{
		GD.Print("[feraescada] -- F4) o Oozaru Dourado (linhagem Primal): o C duplo dentro dele, e o `AplicarForma` chamado de fora --");
		FeMontar(pl, "Normal", Oozaru.LinhagemPrimal, "ssj1", "ssj2");
		double dezoito = Oozaru.Multiplicador(FormaOozaru.Dourado, pl.Class);

		var c = FeGestoNaFera(pl, FormaOozaru.Dourado, () => FtC(mesa, cli, pl));
		AfirmarFe("F4a. (montagem) o Dourado poe os 18x no `ssjBuff`, com o `giantFormbuff` em 1",
				  c.Antes.Fera == FormaOozaru.Dourado && Math.Abs(c.Antes.Ssj - dezoito) < 1e-9 && Math.Abs(c.Antes.Gigante - 1) < 1e-9, $"{c.Antes}");
		AfirmarFe("F4b. **DE MACACO DOURADO O C DUPLO NAO SOBE**: a escada fica na base e os 18x continuam no corpo",
				  c.ComAsRedeas && c.Depois == c.Antes, $"antes {c.Antes} | depois {c.Depois}");
		AfirmarFe("F4c. ...e a recusa diz o motivo", FtDito(c.Ditos, FraseDaFeraNaBancada), FtJuntos(c.Ditos));

		// o `AplicarForma` e chamado de muitos lugares que nao sao a escada (o cargo, a tecnologia, o admin): com o Dourado aceso ele reescrevia o
		// `ssjBuff` pelo multiplicador da escada (a base, 1x) e o macaco ficava dourado so no desenho
		var lateral = FeGestoNaFera(pl, FormaOozaru.Dourado, () => { AplicarForma(pl); return []; });
		AfirmarFe("F4d. **UM `AplicarForma` DE FORA NAO APAGA O DOURADO**: os 18x continuam no `ssjBuff`", lateral.Depois == lateral.Antes,
				  $"antes {lateral.Antes} | depois {lateral.Depois}");
		FeSairDaFera(pl);
	}

	// =====================================================================
	// F5) O PEDIDO DO CEREBRO E O ATALHO `DirectSSJ`
	// =====================================================================
	private void OCerebroEOAtalho(ServerPlayer pl)
	{
		GD.Print("[feraescada] -- F5) o que o cerebro da fera possuida pede (`Transformar`), o que ele le (`LerCapacidades`) e o `DirectSSJ` --");
		FeMontar(pl, "Normal", "Saiyan", "ssj1", "ssj2");
		bool degrauNaBase = LerCapacidades(pl).HaDegrauAcima;

		var le = FeGestoNaFera(pl, FormaOozaru.Regular, () => []);
		bool degrauNaFera = LerCapacidades(pl).HaDegrauAcima;
		AfirmarFe("F5a. **O CEREBRO NAO VE DEGRAU ACIMA NA FERA** (`LerCapacidades`), e ve na base (a contraprova)", degrauNaBase && !degrauNaFera,
				  $"na base {degrauNaBase}; na fera {degrauNaFera} ({le.Antes})");

		var pede = FeGestoNaFera(pl, FormaOozaru.Regular, () => { Transformar(pl, subir: true); return []; });
		AfirmarFe("F5b. **O PEDIDO DE SUBIDA DO SERVIDOR (o `SubirForma` da IA) NAO SOBE NA FERA**", pede.Depois == pede.Antes,
				  $"antes {pede.Antes} | depois {pede.Depois}");

		var atalho = FeGestoNaFera(pl, FormaOozaru.Regular, () => FeOuvir(() => FormaDiretaG4(pl, "1")));
		AfirmarFe("F5c. **O `DirectSSJ` NAO ENTRA NA FORMA DENTRO DO MACACO**, e diz o motivo",
				  atalho.Depois == atalho.Antes && FtDito(atalho.Ditos, FraseDaFeraNaBancada),
				  $"antes {atalho.Antes} | depois {atalho.Depois} | {FtJuntos(atalho.Ditos)}");
		FeSairDaFera(pl);

		FormaDiretaG4(pl, "1");
		PassarACena(pl);
		AfirmarFe("F5d. (contraprova) fora do macaco o mesmo `DirectSSJ` entra no Super Saiyajin", pl.Forma.Atual == "ssj1", pl.Forma.Atual);
		FtABase(pl);

		// ---- F5e, F5f: a RAIVA dentro do macaco. O perfil da fera recusa todo degrau (a F1), mas o PLANO da raiva nao some com ela: a
		// cinematica da furia continua cedendo a vez a forma que a raiva vai despertar, e a forma espera a fera cair (o `DespertarPelaRaiva`
		// ja guardava o macaco). Sem o plano a cena da furia tocava em cima do macaco, e a estreia da forma tocava de novo na queda dele.
		FeMontar(pl, "Normal", "Saiyan");
		pl.Forma.Liberadas.Clear();
		pl.Forma.EstreiaVista.Clear();
		pl.FuriaExtremaAte = NowMs() + 600_000;
		string? planoNaBase = PlanoDaRaiva(pl)?.Alvo.Id;
		VirarFera(pl, FormaOozaru.Regular);
		PassarACena(pl);
		string? planoNaFera = PlanoDaRaiva(pl)?.Alvo.Id;
		bool aCenaCede = AFuriaVaiVirarForma(pl);
		bool esperou = !DespertarPelaRaiva(pl) && pl.Forma.NaBase && pl.Oozaru == FormaOozaru.Regular;
		AfirmarFe("F5e. **A RAIVA QUE DESPERTARIA UMA FORMA NAO PERDE O PLANO DENTRO DO MACACO**: a cinematica da furia cede a vez como fora "
				  + "dele, e a forma espera a fera cair",
				  planoNaBase != null && planoNaFera == planoNaBase && aCenaCede && esperou,
				  $"plano na base {planoNaBase ?? "nenhum"}; na fera {planoNaFera ?? "nenhum"}; a cena cede {aCenaCede}; esperou {esperou}");
		DesfazerOozaru(pl, "bancada: a fera cai com a raiva acesa");
		PassarACena(pl);
		bool despertou = DespertarPelaRaiva(pl);
		string despertouEm = pl.Forma.Atual;
		pl.FuriaExtremaAte = 0;   // (com a raiva acesa o tique seguinte desperta o degrau de cima: a medida e a forma do plano)
		PassarACena(pl);
		AfirmarFe("F5f. ...e, caida a fera com a raiva ainda acesa, a forma do plano desperta", despertou && planoNaBase != null && despertouEm == planoNaBase,
				  $"despertou {despertou}; forma {despertouEm}");
		FtABase(pl);
	}

	// =====================================================================
	// F6) A FORMA GIGANTE E A FERA ESCREVEM O MESMO `giantFormbuff`
	// =====================================================================
	private void AFormaGiganteEAFera(ServerPlayer pl)
	{
		GD.Print("[feraescada] -- F6) a Forma Gigante (soma 0,55 no `giantFormbuff`) com a fera por cima, nas duas ordens e no Dourado --");
		FeMontar(pl, "Normal", Oozaru.LinhagemPrimal, "ssj1", "ssj2");
		RetratoFe naBase = FeRetrato(pl);

		void Gigante()
		{
			_giganteTravaG2.Remove(pl.Id);
			FormaGigante(pl);
		}

		Gigante();
		RetratoFe gigante = FeRetrato(pl);
		VirarFera(pl, FormaOozaru.Regular);
		PassarACena(pl);
		RetratoFe osDois = FeRetrato(pl);
		DesfazerOozaru(pl, "bancada: a fera sai, o gigante fica");
		RetratoFe soGigante = FeRetrato(pl);
		Gigante();
		AfirmarFe("F6a. (montagem) a Forma Gigante liga: `giantFormbuff` 1,55", TemBuffNoRetrato(gigante, 1.55), $"{gigante}");
		AfirmarFe("F6b. **A FERA SOMA O DELA POR CIMA DO GIGANTE** (1,55 + 0,5), e ao sair devolve so o dela", TemBuffNoRetrato(osDois, 2.05)
				  && FeIgual(soGigante, gigante), $"gigante {gigante} | os dois {osDois} | sem a fera {soGigante}");
		AfirmarFe("F6c. **...E, DESLIGADO O GIGANTE, O CORPO VOLTA AOS NUMEROS DA BASE** (e nao a 0,45)", FeIgual(FeRetrato(pl), naBase),
				  $"base {naBase} | no fim {FeRetrato(pl)}");
		FeLimparOGigante(pl, naBase);

		// a outra ordem: a fera primeiro, o gigante por cima, a fera sai, o gigante desliga
		VirarFera(pl, FormaOozaru.Regular);
		PassarACena(pl);
		Gigante();
		DesfazerOozaru(pl, "bancada: a fera sai, o gigante fica");
		Gigante();
		AfirmarFe("F6d. **NA OUTRA ORDEM** (fera, gigante, sai a fera, desliga o gigante) o corpo tambem volta aos numeros da base",
				  FeIgual(FeRetrato(pl), naBase), $"base {naBase} | no fim {FeRetrato(pl)}");
		FeLimparOGigante(pl, naBase);

		// e o Dourado, que zerava o `giantFormbuff` na entrada
		Gigante();
		VirarFera(pl, FormaOozaru.Dourado);
		PassarACena(pl);
		RetratoFe douradoGigante = FeRetrato(pl);
		FeSairDaFera(pl);
		Gigante();
		AfirmarFe("F6e. **O DOURADO NAO APAGA O GIGANTE** (1,55 continua) e, saida a fera e desligado o gigante, o corpo volta aos numeros da base",
				  TemBuffNoRetrato(douradoGigante, 1.55) && FeIgual(FeRetrato(pl), naBase),
				  $"dourado com gigante {douradoGigante} | base {naBase} | no fim {FeRetrato(pl)}");
		FeLimparOGigante(pl, naBase);
	}

	private static bool TemBuffNoRetrato(RetratoFe r, double gigante) => Math.Abs(r.Gigante - gigante) < 1e-9;

	/// <summary>O palco de volta ao comeco entre duas medidas da F6: sem fera, sem o buff e com o campo no valor da base (a medida seguinte
	/// nao herda o defeito que a anterior mediu).</summary>
	private void FeLimparOGigante(ServerPlayer pl, RetratoFe naBase)
	{
		FeSairDaFera(pl);
		DesligarBuff(pl, BuffGiganteG2);
		_giganteTravaG2.Remove(pl.Id);
		pl.Ficha.giantFormbuff = naBase.Gigante;
		pl.Ficha.Tphysoff = naBase.Physoff;
		pl.Ficha.Tspeed = naBase.Speed;
		pl.Ficha.Ttechnique = naBase.Tecnica;
		pl.Ficha.Statify();
	}

	// =====================================================================
	// F7) O CHEFE DE ROTEIRO QUE GANHA A FORMA PELO DANO, DE MACACO
	// =====================================================================
	private void OChefeDeRoteiroNaFera(ServerPlayer pl)
	{
		GD.Print("[feraescada] -- F7) o Guardiao Saiyajin (chefe de roteiro) de macaco: o degrau do Super Saiyajin desfaz a fera antes de entrar --");
		ServerPlayer? chefe = NascerNpc("guardiao_saiyajin", pl.Zone, pl.Pos + new Vec2(6 * ZoneCollision.TileSize, 0), 30_101);
		AfirmarFe("F7a. (montagem) o Guardiao nasce pela fabrica de producao, com roteiro e na base", chefe is { Papel: not null } && chefe.Forma.NaBase,
				  chefe == null ? "o molde nao carregou" : chefe.Forma.Atual);
		if (chefe?.Papel == null) return;
		try
		{
			RetratoFe naBase = FeRetrato(chefe);
			VirarFera(chefe, FormaOozaru.Regular);
			PassarACena(chefe);
			RetratoFe fera = FeRetrato(chefe);
			AvancarEstagio(chefe);
			PassarACena(chefe);
			RetratoFe depois = FeRetrato(chefe);
			AfirmarFe("F7b. **O DEGRAU DO ROTEIRO DESFAZ A FERA E ENTRA NA FORMA**: Super Saiyajin, sem macaco, com o `giantFormbuff` e as somas da base",
					  fera.Fera == FormaOozaru.Regular && depois.Forma == "ssj1" && depois.Fera == FormaOozaru.Nao
					  && FeIgual(depois with { Forma = naBase.Forma, Ssj = naBase.Ssj }, naBase), $"base {naBase} | fera {fera} | depois {depois}");
		}
		finally
		{
			if (chefe.Oozaru != FormaOozaru.Nao) DesfazerOozaru(chefe, "bancada: fim");
			if (_players.ContainsKey(chefe.Id)) RemoverNpc(chefe);
		}
	}

	// =====================================================================
	// F8) SAIR DO JOGO DE MACACO: A FICHA GRAVADA NAO LEVA A FERA
	// =====================================================================
	private void OMacacoQueSaiDoJogo(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, ServerPlayer pl)
	{
		GD.Print("[feraescada] -- F8) sair do jogo de macaco e voltar: a fera nao vai pro disco, e a ficha gravada com ela e curada no login --");
		FeMontar(pl, "Normal", "Saiyan", "ssj1", "ssj2");

		// as duas reguas: o que o MESMO corpo grava ao sair SEM a fera (o disco) e o corpo que o login monta dele
		bool saiu = mesa.SaiDoJogo(cli, ContaDaBancadaDaFeraEscada);
		RetratoFe? discoSemFera = FeNoDisco(mesa);
		ServerPlayer? semFera = saiu ? FeEntrar(mesa, cli) : null;
		AfirmarFe("F8a. (montagem) o corpo sai e volta pela porta, na base e sem fera, e o disco tem a ficha dele",
				  semFera is { Oozaru: FormaOozaru.Nao } && semFera.Forma.NaBase && discoSemFera != null,
				  semFera == null ? $"recusa: {cli.Recusa}" : $"{FeRetrato(semFera)} | disco {discoSemFera}");
		if (semFera == null || discoSemFera is not { } reguaDoDisco) return;
		RetratoFe regua = FeRetrato(semFera);

		VirarFera(semFera, FormaOozaru.Regular);
		PassarACena(semFera);
		RetratoFe fera = FeRetrato(semFera);
		saiu = mesa.SaiDoJogo(cli, ContaDaBancadaDaFeraEscada);
		RetratoFe? discoDeMacaco = FeNoDisco(mesa);
		// (o DISCO, e nao o corpo que volta: a cura do login, medida na F8c, esconderia do corpo a fera que o save tivesse gravado)
		AfirmarFe("F8b. **QUEM SAI DE MACACO NAO GRAVA OS NUMEROS DA FERA**: no disco, `giantFormbuff` 1 e as tres somas no valor de quem saiu sem ela",
				  saiu && fera.Fera == FormaOozaru.Regular && discoDeMacaco is { } gravado && FeIgual(gravado, reguaDoDisco),
				  $"saiu sem fera e gravou {reguaDoDisco} | de macaco {fera} | gravou {discoDeMacaco}");
		ServerPlayer? voltou = saiu ? FeEntrar(mesa, cli) : null;
		AfirmarFe("F8b2. ...e volta pela porta com os numeros de quem saiu sem ela", voltou != null && FeIgual(FeRetrato(voltou), regua),
				  voltou == null ? $"recusa: {cli.Recusa}" : $"saiu sem fera e voltou {regua} | voltou {FeRetrato(voltou)}");
		if (voltou == null) return;

		// a cura: a ficha que JA foi gravada com a fera (o save de antes de 2026-12-06) e limpa no login
		voltou.Ficha.giantFormbuff = Oozaru.Multiplicador(FormaOozaru.Regular, voltou.Class);
		voltou.Ficha.Tphysoff += Oozaru.SomaPhysoff;
		voltou.Ficha.Tspeed += Oozaru.SomaSpeed;
		voltou.Ficha.Ttechnique += Oozaru.SomaTecnica;
		ServerPlayer? curado = FeRelogar(mesa, cli);
		AfirmarFe("F8c. **A FICHA JA GRAVADA COM A FERA E CURADA NO LOGIN**: os numeros da fera plantados na ficha, sem fera nenhuma, saem na volta",
				  curado != null && FeIgual(FeRetrato(curado), regua),
				  curado == null ? $"recusa: {cli.Recusa}" : $"regua {regua} | voltou {FeRetrato(curado)}");
		if (curado == null) return;

		// a outra ficha velha: a Forma Gigante ligada ANTES da fera. A fera de antes de 2026-12-06 ESCREVIA 1,5 por cima dos 1,55 dela, e a
		// gravacao tira os 0,55 da Forma Gigante: no disco ficavam 0,95 e as tres somas da fera. O 0,95 sai da conta de producao -- a Forma
		// Gigante de verdade ligada, o 1,5 da fera de antes plantado por cima, e a porta gravando.
		_giganteTravaG2.Remove(curado.Id);
		FormaGigante(curado);
		bool giganteLigou = Math.Abs(curado.Ficha.giantFormbuff - (regua.Gigante + SomaDaFormaGigante)) < 1e-9;
		curado.Ficha.giantFormbuff = Oozaru.Multiplicador(FormaOozaru.Regular, curado.Class);
		curado.Ficha.Tphysoff += Oozaru.SomaPhysoff;
		curado.Ficha.Tspeed += Oozaru.SomaSpeed;
		curado.Ficha.Ttechnique += Oozaru.SomaTecnica;
		bool saiuDeNovo = mesa.SaiDoJogo(cli, ContaDaBancadaDaFeraEscada);
		RetratoFe? discoDoGigante = FeNoDisco(mesa);
		ServerPlayer? curadoDoGigante = saiuDeNovo ? FeEntrar(mesa, cli) : null;
		AfirmarFe("F8d. **...E A GRAVADA COM A FORMA GIGANTE LIGADA ANTES DA FERA TAMBEM**: o disco fica com `giantFormbuff` 0,95 (o 1,5 da fera "
				  + "de antes menos os 0,55 que a gravacao tira da Forma Gigante) e as tres somas, e o login as tira",
				  giganteLigou && discoDoGigante is { } velho && Math.Abs(velho.Gigante - (Oozaru.MultRegular - SomaDaFormaGigante)) < 1e-9
				  && curadoDoGigante != null && FeIgual(FeRetrato(curadoDoGigante), regua),
				  curadoDoGigante == null
					  ? $"recusa: {cli.Recusa}"
					  : $"gigante ligou {giganteLigou}; disco {discoDoGigante}; regua {regua}; voltou {FeRetrato(curadoDoGigante)}");
	}

	// =====================================================================
	// AS PECAS DA BANCADA
	// =====================================================================
	/// <summary>Do aperto de mao ao corpo no mundo, como SAIYAJIN (o caminho do `FtEntrar`, com a conta desta bancada).</summary>
	private ServerPlayer? FeEntrar(MesaDeClientesCrus mesa, ClienteCruDeTeste cli)
	{
		if (!mesa.Entra(cli) || !mesa.Loga(cli, ContaDaBancadaDaFeraEscada) || cli.Slots is not { Count: > 0 } slots) return null;
		if (slots[0].Ocupado) cli.EscolherSlot(0);
		else
		{
			var ficha = new CharacterDraft
			{
				Name = "Fera", Race = "Saiyan", Planet = "Vegeta", Gender = "Male", ChosenClass = "Saiyan",
				Backstory = "Personagem de bancada: um Saiyajin com rabo, pra medir a escada de formas dentro do macaco gigante.",
			};
			ficha.Age = Math.Min(18, ficha.IdadeMaxima);
			cli.CriarPersonagem(0, ficha);
		}
		return mesa.Bombeia(() => cli.NoMundo || cli.Recusa != null, 8000) && cli.NoMundo ? mesa.CorpoDe(ContaDaBancadaDaFeraEscada) : null;
	}

	/// <summary>Os numeros da ficha que esta NO DISCO agora (o slot 1 da conta da bancada). Sem corpo: a forma e a fera nao moram nela.</summary>
	private static RetratoFe? FeNoDisco(MesaDeClientesCrus mesa) =>
		mesa.NoDisco(ContaDaBancadaDaFeraEscada)?.Ficha is { } f
			? new RetratoFe("disco", FormaOozaru.Nao, f.ssjBuff, f.giantFormbuff, f.Tphysoff, f.Tspeed, f.Ttechnique) : null;

	/// <summary>Sai pela porta (o `Drop` de producao grava) e volta: o corpo novo e montado pelo login a partir do .json.</summary>
	private ServerPlayer? FeRelogar(MesaDeClientesCrus mesa, ClienteCruDeTeste cli) =>
		mesa.SaiDoJogo(cli, ContaDaBancadaDaFeraEscada) ? FeEntrar(mesa, cli) : null;

	/// <summary>
	/// O CORPO DA MEDIDA: a classe nos dois campos (o Oozaru le `pl.Class`, o perfil das formas le `pl.Ficha.Class`), a linhagem, poder de
	/// sobra, as formas pedidas ja assumidas (liberadas, com a estreia vista e 60% de maestria: nenhuma cena no meio da medida) e as duas
	/// feras dominadas o bastante pra as redeas nao fugirem no meio do gesto (a comum a 100%; o Dourado a 90%, que os 100% dele dao o SSJ4).
	/// </summary>
	private void FeMontar(ServerPlayer pl, string classe, string linhagem, params string[] formas)
	{
		FeSairDaFera(pl);
		pl.Class = pl.Ficha.Class = classe;
		if (pl.Ficha.Genoma != null) pl.Ficha.Genoma.Class = classe;
		pl.Ficha.SaiyanLineage = linhagem;
		pl.Ficha.BP = 1e13;
		pl.Ficha.KO = false;
		pl.Ficha.dead = false;
		pl.Ficha.Statify();

		EstadoDeForma est = pl.Forma;
		est.GradesLigados = false;
		foreach (string id in formas)
		{
			est.Liberar(id);
			est.EstreiaVista.Add(Catalogo.Rede(id));
			est.Maestria.Por(id, 60);
		}
		est.Maestria.Por(Oozaru.IdRegular, 100);
		est.Maestria.Por(Oozaru.IdDourado, 90);
		pl.Ficha.Ki = pl.Ficha.MaxKi;
	}

	/// <summary>Sem fera e na base, pelos caminhos de producao (o `DesfazerOozaru` e o "voltar ao normal").</summary>
	private void FeSairDaFera(ServerPlayer pl)
	{
		if (pl.Oozaru != FormaOozaru.Nao) DesfazerOozaru(pl, "bancada: a fera sai");
		FtABase(pl);
	}

	/// <summary>
	/// UM GESTO DENTRO DO MACACO: a fera entra pelo `VirarFera` de producao com o corpo na base, a cena dela passa (os 4 s em que todo gesto
	/// de forma e ignorado), o retrato e tirado, o gesto e feito e o retrato e tirado de novo. Cada gesto ganha uma fera nova.
	/// </summary>
	private (RetratoFe Antes, RetratoFe Depois, List<string> Ditos, int Anuncios, bool ComAsRedeas) FeGestoNaFera(
		ServerPlayer pl, FormaOozaru qual, Func<List<string>> gesto)
	{
		FeSairDaFera(pl);
		VirarFera(pl, qual);
		PassarACena(pl);
		pl.Ficha.Ki = pl.Ficha.MaxKi;
		RetratoFe antes = FeRetrato(pl);
		bool comAsRedeas = !SemAsRedeas(pl);
		EscutaDeAnuncios = [];
		List<string> ditos = gesto();
		int anuncios = EscutaDeAnuncios?.Count ?? 0;
		EscutaDeAnuncios = null;
		return (antes, FeRetrato(pl), ditos, anuncios, comAsRedeas);
	}

	/// <summary>O que o servidor disse por causa de uma chamada direta (sem o fio).</summary>
	private List<string> FeOuvir(Action chamada)
	{
		EscutaDeAvisos = [];
		chamada();
		List<string> ditos = EscutaDeAvisos ?? [];
		EscutaDeAvisos = null;
		return ditos;
	}
}
