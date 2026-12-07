using Godot;
using Jandirus.Core.Skills;
using Jandirus.Core.Social;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// A ABA CARGOS -- quem manda no mundo, e o que cada cargo entrega.
///
/// ============================ A LINGUA DA LEARNING, NESTA ABA ============================
/// Ela era uma fila de botoes de largura total com tres linhas de texto apagado embaixo de cada um
/// (foto de antes: `aba-08-cargos.png`), e o botao era tambem o titulo: cargo ocupado virava linha,
/// cargo vago virava botao, e "reivindicar" ficava escrito ate no botao apagado de quem nao podia.
/// Agora e UM CARTAO POR CARGO, em duas colunas: o nome no cabecalho com as pilulas de estado (VAGO
/// ou o dono; se voce cumpre os requisitos), a descricao como nota, "dá:" e "exige:" como linhas de
/// texto longo, e o botao "Reivindicar" SO no cargo vago que voce pode pegar. O aviso do fim virou
/// uma nota unica. O que a aba DIZ e o de antes: sai da mesma lista que o servidor manda.
/// ==========================================================================================
/// </summary>
public partial class MenuJogo
{
	// =====================================================================
	// CARGOS -- quem manda no mundo
	// =====================================================================
	/// <summary>
	/// A lista de cargos do MUNDO, com quem ocupa cada um e o que falta pra voce.
	///
	/// Mostra os OCUPADOS tambem: saber quem e o Guardiao da Terra e metade do valor de um
	/// sistema de cargos -- a outra metade e poder disputar quando vagar.
	/// </summary>
	private void AbaCargos()
	{
		if (GameClient.Instance is not { } cli) return;

		if (cli.Cargos.Count == 0)
		{
			Aviso("pedindo a lista ao servidor...");
			cli.SendCargo();   // a lista chega e o painel se redesenha sozinho
			return;
		}

		// ============================ A FAIXA: QUANTOS TRONOS ESTAO VAZIOS ============================
		// E o numero desta aba: quem abre Cargos quer saber o que da pra disputar. A legenda diz de
		// quantos, e quantos deles voce ja cumpre -- os tres saem da lista que o servidor mandou
		// (`Dono` vazio, `Falta` vazia, `Dono` = voce), e nao de conta nenhuma feita aqui.
		// ============================================================================================
		int vagos = 0, aptos = 0, seus = 0;
		foreach (GameClient.CargoInfo c in cli.Cargos)
		{
			if (c.Livres > 0) vagos++;   // (2026-10-16) VAGA LIVRE, e nao "sem dono": o Kaioshin com dois de cinco ainda se disputa
			if (c.Falta.Length == 0) aptos++;
			if (c.TemDono(cli.LocalName)) seus++;
		}
		Faixa("Cargos", $"{vagos} vago{(vagos == 1 ? "" : "s")}",
			  $"de {cli.Cargos.Count} no mundo  ·  você cumpre os requisitos de {aptos}"
			  + (seus > 0 ? $"  ·  {seus} {(seus == 1 ? "é seu" : "são seus")}" : ""));

		// (2026-12-05, o pedido 290) A PATRULHA GALACTICA, logo abaixo da faixa e fora da conta dela (nao e trono): ver `CartaoDaPatrulha`.
		if (cli.PatrulhaNaAba.Veio && !CartaoDaPatrulhaForaDeTeste) CartaoDaPatrulha(cli, cli.PatrulhaNaAba);

		// DUAS COLUNAS, como a lista de arvores da Learning: sao ~30 cartoes, e em coluna unica a aba
		// vira um rolo de tres telas. Os textos longos ("dá:") quebram linha dentro da metade.
		GridContainer grade = Colunas();
		foreach (GameClient.CargoInfo c in cli.Cargos) CartaoDeCargo(cli, c, grade);

		Nota("Um cargo tem UM dono no mundo (o Kaioshin tem cinco vagas), e uma alma carrega UM cargo. A escada dos Kaios é a "
			 + "exceção: subir larga o cargo anterior.", _conteudo);
	}

	/// <summary>
	/// UM CARTAO DE CARGO: o nome, as pilulas de estado, a descricao, o que ele DA, o que ele EXIGE, e
	/// o botao de reivindicar quando (e so quando) o trono esta vago e voce cumpre os requisitos.
	///
	/// ============================ O QUE O CARGO E, E O QUE ELE DA ============================
	/// As duas linhas que faltavam. O painel mostrava trinta cargos e o jogador nao tinha como
	/// saber o que nenhum deles entrega -- nem antes de disputar, nem depois de perder. A
	/// descricao vem da `RankDef.Desc` e a dadiva da tabela que o servidor executa de verdade,
	/// **com o que ainda e botao mudo marcado** (ver `OQueOCargoEntrega`, no servidor).
	///
	/// ELAS SAEM PRO CARGO OCUPADO TAMBEM, e nao so pro vago: metade do valor de um sistema de
	/// cargos e saber o que o dono atual ganhou com ele.
	///
	/// "REIVINDICAR" SO EXISTE ONDE DA PRA APERTAR. O botao antigo aparecia apagado em todo cargo vago,
	/// com a palavra "reivindicar" escrita nele -- e um botao que diz o que nao faz ensina errado. O que
	/// falta pra poder apertar esta na linha "exige:", que e a informacao de verdade. Quem decide continua
	/// sendo o SERVIDOR: o clique manda a chave e ele confere tudo de novo.
	/// ==========================================================================================
	/// </summary>
	private void CartaoDeCargo(GameClient cli, GameClient.CargoInfo c, Control pai)
	{
		bool vago = c.Livres > 0;   // (2026-10-16) ha VAGA LIVRE -- num cargo de varias vagas, mesmo com dono
		bool meu = c.TemDono(cli.LocalName);
		bool apto = c.Falta.Length == 0;
		string nome = NomeDoCargo(c.Chave);

		VBoxContainer corpo = Cartao("", pai);
		MarcarCartaoDeItem(corpo, "cargo", nome);

		corpo.AddChild(Cabecalho(nome, vago && apto ? Tema.Destaque : Tema.Texto,
			c.Dono.Length == 0 ? ("VAGO", Tema.Bom)
				: c.Vagas > 1 ? ($"{c.Dono} · {c.Livres} de {c.Vagas} vagas livres", meu ? Tema.Destaque : Tema.Texto)
				: (c.Dono, meu ? Tema.Destaque : Tema.Texto),
			apto ? ("você cumpre os requisitos", Tema.Bom) : ("requisitos em falta", Tema.TextoFraco)));

		if (c.Desc.Length > 0) Nota(c.Desc, corpo);
		if (c.Da.Length > 0) LinhaDeTextoLongo("dá", c.Da, Tema.Texto, corpo);
		if (!apto) LinhaDeTextoLongo("exige", c.Falta, Tema.Perigo, corpo);

		if (!vago || !apto || meu) return;

		var b = new Button
		{
			Text = "Reivindicar",
			TooltipText = "você cumpre os requisitos",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		string chave = c.Chave;
		b.Pressed += () => cli.SendCargo(chave);
		// (2026-10-19) O `alert()` DO DM (`RankQuests.dm:321`), escrito ANTES do clique: o botao ergue o Espirito do Cargo.
		corpo.AddChild(BotaoComDescricao(b, Jandirus.Core.Ranks.ProvaDoCargo.FraseDoBotao));
	}

	private static string NomeDoCargo(string chave) =>
		Jandirus.Core.Ranks.Cargos.Get(chave)?.Nome ?? chave;

	// =====================================================================
	// A PATRULHA GALACTICA NA ABA (2026-12-05, o pedido 290)
	// =====================================================================
	/// <summary>DEFEITO INJETADO (`--diagrankpg`): a aba Cargos nao desenha o cartao da Patrulha (a aba de antes do pedido 290). Falso em jogo, sempre.</summary>
	public static bool CartaoDaPatrulhaForaDeTeste;

	/// <summary>DEFEITO INJETADO (`--diagrankpg`): os botoes Entrar/Sair do cartao da Patrulha nao mandam o verbo. Falso em jogo, sempre.</summary>
	public static bool BotaoDaPatrulhaMudoDeTeste;

	/// <summary>
	/// O CARTAO DA PATRULHA GALACTICA. O dono: *"deveria aparecer na aba de ranks pra entrar e os jogadores q sao desse rank (...) mas n tem q
	/// luta com nenhum espirito pra entrar"*. Largura inteira, logo abaixo da faixa (o "entrar" se acha sem rolar trinta cartoes de trono), e
	/// fora da conta da faixa: ela conta TRONOS vagos, e a Patrulha nao tem trono nem vaga. Marcado "patrulha" (e nao "cargo": a `--diagabas`
	/// conta um cartao "cargo" por trono da lista).
	///   - o cabecalho: a pilula de membro ou a aptidao (as pilulas dos tronos), e quantos membros ha;
	///   - a nota: o que ela e, e que nao ha prova de Espirito;
	///   - "membros": TODOS os gravados, online ou nao (como o dono de um trono), e o "e mais N" quando o servidor cortou a lista;
	///   - "exige": o texto do servidor (`PorQueNaoEntra`), quando nao da pra entrar;
	///   - o botao: entrar (apto e de fora) ou sair (membro) -- os MESMOS verbos dos botoes da aba Other, que
	///     continuam la. O servidor confere tudo de novo no clique e empurra a lista nova pra todo mundo (`AvisarAsAbasDaPatrulha`).
	/// </summary>
	private void CartaoDaPatrulha(GameClient cli, GameClient.PatrulhaNaAbaVista p)
	{
		bool apto = p.Falta.Length == 0;
		VBoxContainer corpo = Cartao("");
		MarcarCartaoDeItem(corpo, "patrulha", "Patrulha Galáctica");
		corpo.AddChild(Cabecalho("Patrulha Galáctica", p.Membro ? Tema.Destaque : Tema.Texto,
			p.Membro ? ("você é membro", Tema.Destaque) : apto ? ("você cumpre os requisitos", Tema.Bom) : ("requisitos em falta", Tema.TextoFraco),
			(p.Total == 0 ? "nenhum membro" : p.Total == 1 ? "1 membro" : $"{p.Total} membros", Tema.Texto)));
		Nota("A polícia da galáxia. Não tem trono nem prova de Espírito: quem cumpre os requisitos entra na hora, e cabem quantos vierem. "
			 + "Quem entra ganha um scouter (o rádio da Patrulha) e missões contra procurados e foragidos.", corpo);

		string[] nomes = p.Nomes ?? [];
		if (nomes.Length > 0)
		{
			LinhaDeTextoLongo("membros", string.Join(", ", nomes), Tema.Texto, corpo);
			// NOME DE GENTE NAO SE TRADUZ (um jogador chamado "Lobo" continua "Lobo"), e a bancada acha a lista pelo metadado
			if (corpo.GetChild(corpo.GetChildCount() - 1) is HBoxContainer linha && linha.GetChild(1) is Label lista)
			{
				lista.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
				lista.SetMeta("membros", true);
			}
		}
		int resto = p.Total - nomes.Length;
		if (resto > 0) Nota(resto == 1 ? "e mais 1 membro" : $"e mais {resto} membros", corpo);
		if (!p.Membro && !apto) LinhaDeTextoLongo("exige", p.Falta, Tema.Perigo, corpo);

		string? verbo = p.Membro ? Jandirus.Server.GameServer.VerboSair : apto ? Jandirus.Server.GameServer.VerboEntrar : null;
		if (verbo == null) return;
		var b = new Button { Text = p.Membro ? "Sair da Patrulha" : "Entrar na Patrulha", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		b.Pressed += () => { if (!BotaoDaPatrulhaMudoDeTeste) cli.SendVerbo(verbo); };
		corpo.AddChild(BotaoComDescricao(b, p.Membro ? "o scouter fica com você"
			: "sem prova de Espírito: o servidor confere os requisitos e você entra na hora"));
	}

	/// <summary>
	/// O PEDACO DESTA ABA NA ASSINATURA DE CACHE (ver `MenuJogo.Assinatura`): tudo que ESTA aba
	/// desenha e que a assinatura basica (em MenuJogo.cs) nao cobre entra aqui, nos mesmos
	/// arredondamentos em que e desenhado.
	///
	/// A BASICA COBRE CHAVE, DONO E "O QUE FALTA". Esta pagina tambem ESCREVE a descricao e o "dá:" de
	/// cada cargo (que so mudam se o servidor mandar outra lista) e o nome de quem ve (a pilula do dono
	/// e o "é seu" da faixa). Os textos entram como COMPRIMENTO somado, e nao inteiros: sao ate 600
	/// caracteres por cargo, e uma assinatura que se compara cinco vezes por segundo nao pode custar
	/// mais que a remontagem que ela evita.
	/// </summary>
	private string ExtraDaAssinaturaDeCargos(SheetState f)
	{
		if (GameClient.Instance is not { } c) return "";
		int letras = 0;
		foreach (GameClient.CargoInfo k in c.Cargos) letras += k.Desc.Length + k.Da.Length;
		// (2026-12-05, o pedido 290) o cartao da Patrulha: sem isto, a lista que o servidor empurra chega e a pagina velha e reaproveitada
		return $"{letras}|{c.LocalName}|{c.PatrulhaNaAba.Assinatura}";
	}
}
