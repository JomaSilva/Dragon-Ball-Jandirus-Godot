using Godot;
using Jandirus.Core.Skills;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// SKILLS, LADO DO SERVIDOR: quem sabe o que, e quem pode comprar o que.
///
/// O catalogo (319 skills em 47 arvores) vem do `skills.json` que o Tools/AssetPipeline extrai
/// da arvore de tipos do DM. Aqui nao ha lista de skill nenhuma escrita a mao -- o que existe e
/// a REGRA: arvore vem da raca, skill pende de arvore, marco e a moeda.
///
/// A VALIDACAO E TODA AQUI e o cliente tem a MESMA funcao (<see cref="SkillBook.PodeAprender"/>,
/// que mora no Core). O cliente usa pra pintar o botao e nao prometer o que vai ser recusado; o
/// servidor usa pra decidir. Uma regra so, nos dois lados -- e o que impede as duas pontas de
/// divergirem em silencio.
/// </summary>
public partial class GameServer
{
	private SkillCatalog? _skills;

	/// <summary>
	/// Marcos que um personagem novo recebe.
	///
	/// Nao e generosidade: sem nenhum marco a aba de aprendizado nasce inteira apagada, e um
	/// jogador novo nao tem como descobrir que o sistema existe. Tres compra as skills de base
	/// de tier 1 e deixa a escolha de vocacao pra ele.
	/// </summary>
	private const int MarcosIniciais = 3;

	private void CarregarSkills()
	{
		const string cs = "res://Assets/Data/skills.json";
		const string ct = "res://Assets/Data/skilltrees.json";
		if (!Godot.FileAccess.FileExists(cs) || !Godot.FileAccess.FileExists(ct))
		{
			GD.PushWarning("[server] sem skills.json -- rode o AssetPipeline (comando 'skills')");
			return;
		}
		_skills = SkillCatalog.Parse(Godot.FileAccess.GetFileAsString(cs), Godot.FileAccess.GetFileAsString(ct));
		GD.Print($"[server] skills: {_skills.Total} entradas ({_skills.Arvores.Count()} arvores)");
	}

	/// <summary>Monta o livro de skills de quem entrou, do save ou do zero.</summary>
	private void PrepararSkills(ServerPlayer pl, CharacterSave? save)   // (2026-12-09, o pedido 333) sem `static`: o Makyo sai pelo `_skills`
	{
		pl.Livro = new SkillBook();
		if (save is { Skills.Count: > 0 }) pl.Livro.Carregar(save.Skills);

		// QUAIS DELAS VIERAM DE UM MESTRE (o `wastaught` do DM). **DEPOIS do `Carregar`**, que e o
		// que a `CarregarEnsinadas` exige pra poder descartar marca orfa.
		//
		// SEM ESTA LINHA a marca morre no logout, e o efeito e exatamente a corrente que o sistema
		// existe pra impedir: aprendeu, deslogou, voltou repassando. E ela some CALADA -- a skill
		// continua no livro, so o "nao repassa" evapora.
		if (save is { SkillsEnsinadas.Count: > 0 }) pl.Livro.CarregarEnsinadas(save.SkillsEnsinadas);

		// QUAIS DELAS FORAM COMPRADAS (o `investedskills` do DM): so elas devolvem marco. **DEPOIS das ensinadas**,
		// que a leitura descarta, e SEM o `Count > 0` das irmas: o campo NULO e o save de antes da lista (tudo o
		// que ninguem ensinou conta como comprado) e a lista VAZIA e quem nao comprou nada -- ver
		// `SkillBook.CarregarCompradas` e `CharacterSave.SkillsCompradas`.
		pl.Livro.CarregarCompradas(save?.SkillsCompradas);

		// A CASA ESCOLHIDA nas skills de escolha unica, pela MESMA razao e na MESMA ordem: e um
		// dado a mais sobre uma skill que ele ja sabe, e o leitor descarta escolha orfa.
		if (save is { SkillsEscolhas.Count: > 0 }) pl.Livro.CarregarEscolhas(save.SkillsEscolhas);
		// O QUE A COMPRA SOMOU NA FICHA (o `storedBP` do DM), pelo mesmo motivo e na mesma ordem.
		if (save is { SkillsGanhos.Count: > 0 })
		{
			pl.Livro.CarregarGanhos(save.SkillsGanhos);
		}
		if (save != null && save.MarcosTotais > 0)
		{
			pl.Livro.MarcosTotais = save.MarcosTotais;
			pl.Livro.MarcosLivres = save.MarcosLivres;
			pl.Livro.MarcosPorBp = save.MarcosPorBp;
		}
		else pl.Livro.Conceder(MarcosIniciais);

		// AS SKILLS QUE O DONO TIROU DO JOGO saem do livro de quem as tinha, com os marcos de volta pra
		// quem as comprou. DEPOIS dos marcos do save, que e sobre eles que o reembolso soma. O recado sai
		// mais adiante no login, quando ja ha tela pra le-lo (`AvisarDasAposentadas`).
		pl.SkillsQueSairam = SkillsAposentadas.Limpar(pl.Livro);
		// ...e as FECHADAS que ele tinha comprado (o verb delas nao existe aqui): os marcos voltam. Ver `SkillsFechadas`.
		pl.SkillsQueFecharam = SkillsFechadas.Limpar(pl.Livro);
		// (2026-10-18) ...e o MAJIN que tinha a `Regenerate` troca pelo Sleep, sem pagar nem receber marco: a compra continua compra. Ver
		// `Races.SonoDoMajin`.
		pl.SonoTrocado = Jandirus.Core.Races.SonoDoMajin.Migrar(pl.Livro, pl.Race);
		// (2026-10-27, o pedido 125) ...e o KAI KAI de quem nao e Kai nem despertou o God Ki sai do livro -- a regra do 108 pra tras (o dono:
		// *"a cagada ja foi feita kkkk jogadores ja ensinaram pra geral"*). Sem marco: fora da raca ele so chegava por licao, heranca ou
		// presente, e a copia ensinada nao custou nada (`EnsinoDeSkill.Esquecer`). A raca e a ficha ja vieram do save (`ParaJogador`).
		pl.KaiKaiTirado = pl.Livro.Sabe(EnsinoDeSkill.KaiKai) && !EnsinoDeSkill.AlcancaOKaiKai(pl.Race, pl.Ficha);
		if (pl.KaiKaiTirado) pl.Livro.Esquecer(EnsinoDeSkill.KaiKai);
		// (2026-12-08, o pedido 327) ...e o Saiyan Kai que esta regra deixava sem o Kai Kai (antes do pedido ela nao conhecia a classe) o
		// recebe de volta, UMA vez: a marca fica gravada, e quem o esquecer depois nao o ganha de novo. O dono: *"faca com quem ja pediu
		// recupere oq perdeu"*. Como ele o tinha (comprado, ensinado) nao ficou gravado em lugar nenhum: volta dado, sem marco.
		bool saiyanKai = string.Equals(pl.Ficha.Class, Jandirus.Core.Forms.Catalogo.ClasseRose, StringComparison.Ordinal);
		pl.KaiKaiDevolvido = saiyanKai && !pl.Ficha.KaiKaiDoCorpoDevolvido && !pl.Livro.Sabe(EnsinoDeSkill.KaiKai);
		if (pl.KaiKaiDevolvido) pl.Livro.Dar(EnsinoDeSkill.KaiKai);
		if (saiyanKai) pl.Ficha.KaiKaiDoCorpoDevolvido = true;
		// (2026-12-08, o pedido 333) ...e as skills do MAKYO saem do livro de quem nao e Makyo. O dono: *"nenhuma skill de makyo deveria ser
		// ensinavel"* e *"quem aprendeu isso sem ser makyo faca perder"*. Ser Makyo e alcancar a arvore racial dele: a raca, ou o sangue do
		// bio (`EnsinoDeSkill.AlcancaOMakyo`). Sem marco, como o Kai Kai do 125: fora da raca elas so chegavam por licao, heranca ou
		// presente, e nenhuma dessas portas cobra.
		pl.MakyoTiradas = [];
		if (_skills != null && !EnsinoDeSkill.AlcancaOMakyo(Jandirus.Core.Races.SangueDoBio.RacaComSangue(pl.Race, pl.Ficha)))
			foreach (string path in pl.Livro.Aprendidas.ToList())
				if (_skills.Get(path) is { } doMakyo && EnsinoDeSkill.DoMakyo(doMakyo))
				{
					pl.Livro.Esquecer(path);
					if (!pl.MakyoTiradas.Contains(doMakyo.Nome)) pl.MakyoTiradas.Add(doMakyo.Nome);
				}

		MigrarRazao(pl, save);
	}

	/// <summary>
	/// O RECADO DE QUEM PERDEU UMA SKILL PRA UMA DECISAO DO JOGO. Sem ele o jogador abriria a aba de
	/// aprendizado e acharia uma casa a menos e um marco a mais, sem ninguem ter dito por que.
	/// </summary>
	private void AvisarDasAposentadas(ServerPlayer pl)
	{
		foreach ((SkillsAposentadas.Aposentada skill, int devolvidos) in pl.SkillsQueSairam)
			Avisar(pl, devolvidos > 0
				? $"a habilidade {skill.Nome} saiu do jogo e foi tirada do seu livro. {devolvidos} marco(s) gasto(s) nela "
				  + $"voltaram: você tem {pl.Livro.MarcosLivres} livre(s) pra gastar na aba de aprendizado."
				: $"a habilidade {skill.Nome} saiu do jogo e foi tirada do seu livro.");
		pl.SkillsQueSairam = [];

		if (pl.SonoTrocado) Avisar(pl, Jandirus.Core.Races.SonoDoMajin.AvisoDaTroca);
		pl.SonoTrocado = false;

		// (2026-10-27, o pedido 125) o Kai Kai fora da regra que o login tirou -- ver `PrepararSkills`
		if (pl.KaiKaiTirado)
			Avisar(pl, "o Kai Kai saiu do seu livro: desde a 0.5.2 ele é só de quem é Kai ou já despertou o God Ki -- desperte o God Ki e um Kai "
					 + "pode te ensinar de novo.");
		pl.KaiKaiTirado = false;

		// (2026-12-08, o pedido 327) o Kai Kai devolvido ao Saiyan Kai -- ver `PrepararSkills`
		if (pl.KaiKaiDevolvido)
			Avisar(pl, "o Kai Kai voltou pro seu livro: o corpo de Saiyajin não apaga o que um Kaioshin sabe.");
		pl.KaiKaiDevolvido = false;

		// (2026-12-08, o pedido 333) as skills do Makyo que o login tirou de quem nao e Makyo -- ver `PrepararSkills`
		if (pl.MakyoTiradas.Count > 0)
			Avisar(pl, $"as habilidades do Makyo ({string.Join(", ", pl.MakyoTiradas)}) saíram do seu livro: elas são só de quem é Makyo e "
					 + "não se ensinam mais.");
		pl.MakyoTiradas.Clear();

		foreach ((SkillsFechadas.Fechada skill, int devolvidos) in pl.SkillsQueFecharam)
			Avisar(pl, $"a habilidade {skill.Nome} ainda não existe neste jogo (falta {skill.Falta}) e saiu do seu livro. "
					 + $"{devolvidos} marco(s) gasto(s) nela voltaram: você tem {pl.Livro.MarcosLivres} livre(s).");
		pl.SkillsQueFecharam = [];

		foreach (GanhoNaCompra.CompraAntigaDevolvida d in pl.ComprasAntigasDevolvidas)
		{
			string devolveu = string.Join(", ", d.Campos.Select(kv => $"{NomesLegiveis.Campo(kv.Key)} -{kv.Value:0.##}"));
			Avisar(pl, devolveu.Length > 0
				? $"a {d.Nome} que você comprou era a versão antiga: saiu do livro, {d.Marcos} marco(s) voltaram "
				  + $"(você tem {pl.Livro.MarcosLivres} livre(s)) e o corpo devolveu {devolveu}. compre de novo pra ganhar 5% de BP."
				: $"a {d.Nome} que você comprou era a versão antiga: saiu do livro e {d.Marcos} marco(s) voltaram "
				  + $"(você tem {pl.Livro.MarcosLivres} livre(s)). compre de novo pra ganhar 5% de BP.");
			GD.Print($"[skills] {pl.Name}: {d.Nome} antiga devolvida (+{d.Marcos} marcos, {devolveu})");
		}
		pl.ComprasAntigasDevolvidas = [];
	}

	/// <summary>A versao do razao que este servidor grava. Ver `CharacterSave.RazaoVersao`.</summary>
	public const int RazaoVersaoAtual = 1;

	/// <summary>
	/// OS CAMPOS QUE NASCERAM NESTE LOTE. Um save de versao 0 pode ter qualquer um deles no razao como
	/// "ja aplicado" -- sem o campo existir, o `Aplicar` registrava o total inteiro mesmo assim. A
	/// lista e fechada e datada de proposito: e a lista do que NAO existia antes da versao 1.
	/// </summary>
	private static readonly string[] CamposNovosNaVersao1 =
		["pitted", "HPregenbuff", "KaiokenMastery", "RegenerationDeSkill", "SpiritFistCost", "SpiritFistDamage"];

	/// <summary>
	/// A MIGRACAO UNICA DO RAZAO. Save antigo (versao 0): tira do razao os campos que nao existiam,
	/// pra que o proximo `Aplicar` os aplique de verdade. Roda UMA vez porque o save sai gravado com
	/// a versao atual -- rodar de novo num save ja migrado somaria o buff duas vezes.
	/// </summary>
	private static void MigrarRazao(ServerPlayer pl, CharacterSave? save)
	{
		if (save == null || save.RazaoVersao >= RazaoVersaoAtual) return;
		foreach (string campo in CamposNovosNaVersao1)
		{
			pl.Ficha.BuffsDeSkill.Remove(campo);
			pl.Ficha.FlagsDeSkill.Remove(campo);
			pl.Ficha.MultsDeSkill.Remove(campo);
			save.Niveis?.Somados.Remove(campo);
			save.Niveis?.Multiplicados?.Remove(campo);
		}
	}

	/// <summary>
	/// Poe no corpo os buffs de tudo que a pessoa sabe, e reconta a ficha.
	///
	/// CHAMADO NO LOGIN TAMBEM, e nao so ao aprender: buff de skill e permanente, mas ele vive
	/// no <see cref="Fighter"/>, que e reconstruido do save a cada entrada. Sem reaplicar aqui, a
	/// pessoa perde no relog tudo que comprou -- em silencio, porque a skill continua na lista.
	/// A aplicacao e idempotente de proposito (ver <see cref="EfeitosDeSkill"/>); reaplicar sem
	/// necessidade nao empilha.
	/// </summary>
	private void AplicarEfeitos(ServerPlayer pl)
	{
		if (_skills == null) return;

		// O QUE UM DEGRAU JA CRUZADO CONCEDE E O LIVRO AINDA NAO TEM (o Sense do nivel 5 do Ki
		// Unlocked). Entra ANTES de aplicar: a skill concedida tem os proprios efeitos e poderes.
		if (ConcederPorDegrau(pl) > 0) AplicarPoderes(pl);

		EfeitosDeSkill.Aplicar(pl.Ficha, _skills, pl.Livro.Aprendidas, pl.Livro.Escolhas);

		// A ORDEM IMPORTA: os contadores `bodyskill`/`bodyreadiness`/`kieffusionskill` acabaram de
		// ser escritos pelos efeitos, e sao eles que as regras das arvores leem (`growbranches()`,
		// extraido em `skills.json`). Recalcular antes disso usaria os valores da compra ANTERIOR
		// -- a arvore nova so apareceria na proxima skill comprada, e o jogador atribuiria isso a
		// sorte. O contexto le a ficha AO VIVO, entao ele e guardado no livro e continua certo.
		//
		// O `enableskill` DISPARADO POR DEGRAU entra pelo mesmo contexto, tambem ao vivo: e o que
		// acende Advanced Ki Awareness no nivel 100 da Basic (Mind.dm:186) -- ver `SkillBook.AvaliarArvore`.
		var abertasAntes = new HashSet<string>(pl.Livro.Destravadas, StringComparer.OrdinalIgnoreCase);
		ContextoDeRegra ctx = ContextoDeRegra.De(pl.Ficha, pl.Race, pl.Class);
		ctx.DestravadasPorDegrau = () => pl.Niveis.Destravadas();
		// O QUE A FICHA NAO SABE E O SERVIDOR SABE (o territorio, a maestria das formas) entra na FRENTE do leitor de
		// campos -- ver `ContadorDoServidor`. Ao vivo, como o resto do contexto: ele fica guardado no livro.
		Func<string, double?> daFicha = ctx.Contador;
		ctx.Contador = nome => ContadorDoServidor(pl, nome) ?? daFicha(nome);
		// (v0.3.0) a RACA COM SANGUE: o bio abre as arvores raciais das doadoras -- ver `SangueDoBio`
		pl.Livro.Recalcular(_skills, ctx, RacaComSangue(pl), pl.Class);
		// (2026-10-20) a arvore do Aprendiz de Kaioshin nao vem de treino: quem a anuncia e o vinculo (`VincularAoKaioshin`), uma frase so
		foreach (string p in pl.Livro.Destravadas)
			if (!abertasAntes.Contains(p) && _skills.Get(p) is { } arv && (Jandirus.Core.Ranks.AprendizDeKaioshin.TreinoAnunciaDeTeste || !string.Equals(p, Jandirus.Core.Ranks.AprendizDeKaioshin.Arvore, StringComparison.OrdinalIgnoreCase)))
				Avisar(pl, $"o que voce treinou abriu um caminho novo: {arv.Nome} -- olhe a aba de aprendizado.");

		// O EIXO DA CURA E REFEITO: as skills que somam no `Regeneration` do genoma (Doll
		// Regeneration, Regenerate, Grace) acabaram de mexer em `RegenerationDeSkill`, e o corpo
		// guarda o PERFIL derivado dele -- e o `assign_regen()` que o DM roda depois do `add_to_stat`.
		if (pl.Combate != null) pl.Combate.Corpo.Regen = EixoDeRegen(pl.Race, pl.Ficha);

		pl.Ficha.Statify();
		pl.SigAtributos = "";

		// O ESTADO DAS ARVORES MUDOU (ou pode ter mudado) e ele viaja no `S2C.Skills`: a assinatura
		// do pacote cobre o estado, entao quem chama `MandarSkills` depois disto manda so se mudou.
		MandarSkills(pl);
	}

	/// <summary>
	/// O IDENTIFICADOR DE REGRA DE ARVORE QUE SO O SERVIDOR RESPONDE (`AcendedoresDoPort.EDoServidor`): nao e campo
	/// da ficha, e a regra do DM o pergunta mesmo assim. Nulo = nao e comigo (o leitor de campos responde).
	///
	/// `temOndeErguerAEstatua` -- `savant.signature == Earth_Guardian || conq_owns_any(savant.signature)`
	/// (`namekian.dm:24`): as duas perguntas de territorio que a propria estatua ja fazia (`ErguerEstatua`).
	///
	/// (2026-10-19) `comMestreKaioshin` -- o vinculo de aprendiz de Kaioshin de pe (`GameServer.AprendizDeKaioshin.cs`): abre a arvore dele.
	/// </summary>
	private double? ContadorDoServidor(ServerPlayer pl, string nome) =>
		nome == AcendedoresDoPort.TemOndeErguer ? (EhGuardiao(pl) || DominaAlgum(pl.Assinatura) ? 1 : 0)
		: nome == AcendedoresDoPort.ComMestreKaioshin ? (EAprendizDeKaioshin(pl) ? 1 : 0)
		: null;

	// =====================================================================
	// O KI LIBERADO -- as duas pecas que a tecla C exige
	// =====================================================================
	/// <summary>
	/// DESTRAVA O KI: a compra da raiz da arvore E o degrau que acende o `canPower`.
	///
	/// ============================ SAO DUAS PECAS, E ELAS NAO SAO A MESMA ============================
	/// `Ki_Unlocked` e uma SKILL COMPRADA: ela carrega os flags do proprio catalogo
	/// (`KiUnlockPercent`, `MeditateGivesKiRegen`) e quem os escreve e o <see cref="AplicarEfeitos"/>.
	/// `Basic_Ki_Control` no NIVEL 5 e outro canal: o flag `canPower=1` mora num DEGRAU do
	/// `niveis.json`, e quem o escreve e o <see cref="Jandirus.Core.Skills.NiveisDeSkill.Aplicar"/>.
	/// E o `canPower` -- e so ele -- que deixa a carga do C passar de 100%.
	///
	/// Ter uma sem a outra e o modo de falhar silencioso deste sistema: meditar regenera Ki e o C nao
	/// carrega, ou o C carrega e a meditacao nao rende nada. Por isso as duas moram numa funcao so.
	/// ==========================================================================================
	///
	/// ============================ E POR QUE O `Basic_Ki_Control` TAMBEM ENTRA NO LIVRO ============================
	/// A versao anterior desta logica (`--kiteste`) escrevia so o NIVEL, sem por a skill no livro. O
	/// nivel nao sobrevive a isso: `NiveisDeSkill.Efetor` comeca chamando `Sincronizar(livro)`, que
	/// APAGA todo path que o livro nao conhece ("skill esquecida perde o nivel"). Ou seja, o degrau 5
	/// era removido no primeiro tique do efetor e o nivel nunca chegava ao save -- so nao aparecia
	/// como defeito porque o `canPower` ja escrito no `Fighter` nao e desfeito por ninguem (flag se
	/// escreve, nao se acumula) e porque a flag de bancada reaplicava tudo a cada login.
	///
	/// Numa concessao de RUNTIME isso deixaria de ser invisivel: o admin liberaria o Ki, jogaria, e
	/// perderia o `canPower` no relog seguinte sem uma linha explicando. Dar a skill custa nada
	/// (`SkillBook.Dar` e presente, nao compra) e faz o nivel persistir pelo caminho normal.
	/// ======================================================================================================
	/// </summary>
	private static void LiberarOKi(ServerPlayer pl)
	{
		pl.Livro.Dar(SkillKiUnlocked);
		pl.Livro.Dar(SkillKiControl);
		pl.Niveis.Por(SkillKiControl, 5);
	}

	/// <summary>
	/// CONFERE QUE A CONCESSAO PEGOU, e nao so que ela foi escrita.
	///
	/// Os dois canais (skill -> flag, degrau -> flag) ja se romperam neste projeto -- a
	/// `Tools/AssetPipeline/CargaBench.cs` existe por causa disso. "Nao deu erro" nao e prova: podia
	/// ser o personagem nao ter nascido, ou o `niveis.json` nao ter sido gerado. A linha imprime os
	/// DOIS canais e o teto de carga, e devolve se esta inteiro.
	/// </summary>
	private static bool ConferirKiLiberado(ServerPlayer pl, string origem)
	{
		bool ok = pl.Ficha.canPower != 0 && pl.Ficha.MeditateGivesKiRegen != 0;
		string msg = $"[server] {origem} em `{pl.Name}`: canPower={pl.Ficha.canPower:0} "
				   + $"MeditateGivesKiRegen={pl.Ficha.MeditateGivesKiRegen:0} "
				   + $"kicapacity={pl.Ficha.kicapacity:0.00} powerupcap={pl.Ficha.powerupcap:0.00}";
		if (ok) GD.Print(msg + "  OK");
		else GD.PushError(msg + "  <<< NAO PEGOU: o elo skill -> flag esta roto "
						+ "(ver Tools/AssetPipeline/CargaBench.cs)");
		return ok;
	}

	/// <summary>
	/// O aviso de aprendizado DIZ O QUE MUDOU. "voce aprendeu Backstab" nao ensina nada; o
	/// jogador nao tem como saber se comprou um numero ou uma tecnica, e as duas coisas se jogam
	/// de jeitos opostos. Skill sem efeito portado admite isso em vez de fingir.
	///
	/// (2026-10-13) E SO ADMITE QUANDO E VERDADE. Este aviso olhava so o que a COMPRA da, e dizia "(sem efeito
	/// mecanico ainda)" de duas populacoes que funcionam: a skill que rende POR NIVEL (as pericias de Ki -- comprar a
	/// Basic Ki Gathering nao soma nada na hora, e cada cinco niveis dela somam) e a que o servidor escreveu a mao
	/// (`EfeitosEscritosAMao`). O dono leu a frase na Basic Ki Gathering. A pergunta agora e a mesma da ficha
	/// (`FichaDeSkill.TemEfeitoPortado`).
	/// </summary>
	private static string EfeitoEmTexto(Skill s)
	{
		// SO O VERB QUE TEM CORPO SE ANUNCIA (2026-10-13): "nova habilidade: X" de um X que nao existe neste jogo
		// mandava o jogador procurar um botao que nao esta em lugar nenhum. Ver `Tecnicas.TemCorpo`.
		string[] vivos = [.. s.Verbos.Where(v => AvisoAnunciaVerbMortoDeTeste || Tecnicas.TemCorpo(v))];
		if (vivos.Length > 0)
			return $"voce aprendeu {s.Nome} -- nova habilidade: {string.Join(", ", vivos.Select(v => Tecnicas.Get(v)?.Nome ?? NomesLegiveis.Habilidade(v)))}.";
		if (s.Buffs.Count > 0)
			return $"voce aprendeu {s.Nome} ({string.Join(", ", s.Buffs.Select(b => $"{NomesLegiveis.Campo(b.Key)} {b.Value:+0.##;-0.##}"))}).";
		// A ESCOLHA UNICA que pergunta: sem casa escolhida ela nao rende nada (e fiel), entao o aviso
		// tem que mandar escolher -- senao a Holy Trinity parece uma compra que nao fez nada.
		if (s.Escolhas.Length > 0 && s.EscolhaSegue.Length == 0)
			return $"voce aprendeu {s.Nome} -- escolha uma casa com `skill_escolha {s.Path}`.";
		// O ESTILO DE LUTA (2026-10-13): Martial Arts, Kame Style e as outras seis so dao isto, e o aviso as chamava
		// de "sem efeito mecanico" -- a regua da `--v021teste` achou as oito.
		if (s.Estilo.Length > 0)
			return $"voce aprendeu {s.Nome} -- novo estilo de luta: {s.Estilo} (assuma a postura na aba Skills).";
		if (s.Escolhas.Length > 0 || s.Genes.Count > 0 || s.Mults.Count > 0 || s.Flags.Count > 0 || s.Compra.Length > 0
			|| s.PorRaca.Length > 0)
			return $"voce aprendeu {s.Nome}.";
		if (!AvisoSoOlhaACompraDeTeste)
		{
			if (EfeitosEscritosAMao.De(s.Path) is { } feitoAMao) return $"voce aprendeu {s.Nome}: {feitoAMao}.";
			if (RegrasDeNivel.Get(s.Path) is { } regra && Array.Exists(regra.Degraus, FichaDeSkill.DegrauTemEfeito))
				return $"voce aprendeu {s.Nome} -- ela rende por NIVEL: sobe com o treino, e a ficha dela (aba Passivas) diz o que cada nivel da.";
		}
		return $"voce aprendeu {s.Nome} (sem efeito mecanico ainda).";
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v021teste`): o aviso de compra volta a olhar so o que a compra da -- a skill que
	/// rende por nivel e a escrita a mao voltam a ser anunciadas como "sem efeito mecanico ainda". A v0.2.0.
	/// </summary>
	internal static bool AvisoSoOlhaACompraDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v021teste`): o aviso de compra volta a anunciar "nova habilidade: X" de todo verb
	/// da skill, tenha X corpo neste jogo ou nao -- a v0.2.0, em que o jogador ia procurar o botao.
	/// </summary>
	internal static bool AvisoAnunciaVerbMortoDeTeste;

	/// <summary>
	/// "Quero comprar esta skill." O cliente manda o typepath; quem decide e aqui.
	///
	/// A RECUSA VOLTA COM MOTIVO, e isso nao e enfeite: "faltam marcos" e "sua raca nunca vai
	/// poder" mandam o jogador fazer coisas opostas. O original engolia a diferenca e a pessoa
	/// ficava juntando marco pra uma skill que nunca ia abrir.
	/// </summary>
	private void Aprender(ServerPlayer pl, string path)
	{
		if (_skills == null) { Avisar(pl, "o servidor esta sem catalogo de skills."); return; }

		// ============================ O `vilao:` ERA `false` CRAVADO ============================
		// Enquanto foi assim, **ninguem no port conseguia aprender Planet Destroy** -- a unica skill
		// `vilao: 1` do catalogo (1 de 366 entradas do `skills.json`). A recusa saia com o texto
		// certo ("so um vilao aprende isso") sobre uma condicao que nao existia, o que e a pior
		// forma de uma regra estar quebrada: ela PARECE ligada.
		//
		// Agora a pergunta e a ficha, e a ficha e escrita por admin (`admin_vilao`) -- literal ao
		// `villainonly = 1 //only an admin-designated Villain can learn it` (`Planets.dm:382`).
		// Ver `GameServer.EhVilao`.
		// ==================================================================================
		Veredito v = pl.Livro.Avaliar(_skills, path, RacaComSangue(pl), pl.Class, vilao: EhVilao(pl));
		Recusa r = v.Motivo == Recusa.Pode
			? pl.Livro.Aprender(_skills, path, RacaComSangue(pl), pl.Class, vilao: EhVilao(pl))
			: v.Motivo;
		if (r != Recusa.Pode)
		{
			Avisar(pl, Motivo(v));
			return;
		}

		Skill s = _skills.Get(path)!;
		GD.Print($"[server] {pl.Name} aprendeu '{s.Nome}' ({SkillCatalog.CustoDe(s)} marcos, restam {pl.Livro.MarcosLivres})");
		Avisar(pl, EfeitoEmTexto(s));
		AnotarACompraDoAprendiz(pl, path);   // (2026-10-19) a compra feita pelo aprendizado de Kaioshin -- ver `GameServer.AprendizDeKaioshin.cs`
		AplicarNiveisDeTeste(pl, so: path);   // `--nivelteste`: a skill comprada ja nasce no nivel pedido (so bancada)

		// O GANHO NA COMPRA COM EXPRESSAO -- One Hundred e One Training: `BP += max(1, BP*0.05)`
		// (One Hundred, Bodybuilding.dm:89-92). Uma vez, agora, sobre a ficha de agora; o que somou
		// fica no livro pra ser devolvido ao esquecer. Ver `GanhoNaCompra`.
		Dictionary<string, double> somou = GanhoNaCompra.Aplicar(pl.Ficha, pl.Livro, s);
		if (somou.Count > 0)
			Avisar(pl, "seu corpo absorve o treino: " + string.Join(", ",
				somou.Select(kv => $"{NomesLegiveis.Campo(kv.Key)} {kv.Value:+0.##;-0.##}")) + ".");

		// O PACOTE SAI DE DENTRO DO `AplicarEfeitos`, depois do recalculo das arvores -- manda-lo
		// antes daqui entregava a lista nova com o estado VELHO das arvores, e um segundo pacote
		// logo atras. A assinatura (marcos, contagem, estado) garante que ele sai.
		AplicarPoderes(pl);
		AplicarEfeitos(pl);
	}

	// =====================================================================
	// O QUE UM DEGRAU DE NIVEL CONCEDE E ACENDE
	// =====================================================================
	/// <summary>
	/// CONCEDE o que os degraus ja cruzados entregam e o livro ainda nao tem -- o
	/// `var/datum/skill/A = new/datum/skill/sense; A.learn(savant, 1)` do Mind.dm:103-104, lido do
	/// NIVEL (e nao do instante da subida): quem passou do 5 antes de este canal existir recebe o
	/// Sense no login. Devolve quantas skills entraram.
	///
	/// A SKILL `flying` que o nivel 30 do Ki Unlocked entregaria (Mind.dm:109-110) NAO e concedida: o dono
	/// cortou o voo-por-skill -- "voar tem que LIBERAR SOZINHO ao chegar em metade da maestria do Ki, e antes
	/// disso nem aparecer" (ver `GameServer.Voo.PodeVoar`). O desvio mora no Core (`DegrausDoPort.NaoConcede`),
	/// onde a ficha da skill tambem o le: a tela nao pode anunciar o que esta funcao pula.
	/// </summary>
	private int ConcederPorDegrau(ServerPlayer pl)
	{
		if (_skills == null || pl.Livro == null || pl.Niveis == null) return 0;
		int n = 0;
		foreach ((string path, int nivel) in pl.Niveis.ConcessoesPendentes(pl.Livro).ToList())
		{
			if (DegrausDoPort.NaoConcede(path) || _skills.Get(path) is not { Arvore: false } s) continue;
			pl.Livro.Dar(path);
			// o `baselevel` do `learn()` -- so tem onde morar em skill COM regra de nivel (`Por` ignora
			// as outras; o Sense e uma delas: o effector dele e quarentena inteira, entao o 1 nao muda nada)
			pl.Niveis.Por(path, nivel);
			Avisar(pl, $"voce recebe {s.Nome}.");
			GD.Print($"[server] {pl.Name} recebeu '{s.Nome}' por degrau de nivel (nivel {nivel})");
			n++;
		}
		return n;
	}

	/// <summary>
	/// O PROGRESSO DAS SKILLS, NO CHAT -- o `Check_Skill_Stats` do original (`skill.dm:110-128`: "Level: 3/100",
	/// "Experience: 1200/5000"), que este port nao tinha em lugar nenhum.
	///
	/// E a outra metade do item 4 do playtest: o bonus de meditar existia e era aplicado, e ninguem tinha como
	/// VER -- o nivel e o exp nao viajam no pacote de skills (so a subida de nivel virava uma linha de chat, e o
	/// primeiro nivel do Ki Unlocked de um recem-nascido leva perto de uma hora meditando). A funcao que
	/// responde isto ja existia no Core (`NiveisDeSkill.Andamento`) e nao tinha chamador.
	/// </summary>
	private void VerProgressoDasSkills(ServerPlayer pl)
	{
		if (_skills == null || pl.Livro == null) return;

		var linhas = new List<string>();
		foreach ((string path, int nivel, _) in pl.Niveis.Todas)
		{
			if (!pl.Livro.Sabe(path) || _skills.Get(path) is not { } skill) continue;
			(double exp, double barreira) = pl.Niveis.Andamento(_skills, path);
			linhas.Add(barreira > 0
				? $"{skill.Nome}: nível {nivel}/{Math.Max(1, skill.MaxNivel)} — {exp:N0} de {barreira:N0} de exp ({exp / barreira * 100:0}%)"
				: $"{skill.Nome}: nível {nivel} (no teto)");
		}

		if (linhas.Count == 0)
		{
			Avisar(pl, "nenhuma skill sua sobe de nível sozinha ainda. A primeira é o Ki Unlocked (aba Learning, árvore da Mente).");
			return;
		}

		linhas.Sort(StringComparer.OrdinalIgnoreCase);
		Avisar(pl, $"PROGRESSO DAS SKILLS ({linhas.Count}). Meditar faz as de Ki subirem mais rápido:");
		foreach (string l in linhas) Avisar(pl, "  " + l);
	}

	/// <summary>
	/// O `skillpointMod` DESTE CORPO, composto do genoma como os outros stats de raca (`Genome.Build`): um
	/// mestico tem a media ponderada dos ancestrais, como no original. Sem genoma ou sem catalogo, 1.
	/// </summary>
	private double ModDeMarcosDe(ServerPlayer pl)
	{
		if (_racas == null || pl.Ficha.Genoma == null) return 1;
		double mod = pl.Ficha.Genoma.Build(_racas.Protos).Stats.GetValueOrDefault("Skillpoint Mod", 1);
		return mod > 0 ? mod : 1;
	}

	/// <summary>
	/// OS MARCOS QUE O BP DEVE A ESTE CORPO -- o `processpoints()` + `HandleLevel()` do original
	/// (`scaling.dm:1-13`, `mobhandlers.dm:7-22`). A regra e os numeros moram em <see cref="MarcosDeBp"/>.
	///
	/// POR ESTADO, a 5 Hz, e nao no instante de cada ganho: o BP base sobe por uma duzia de caminhos (treino,
	/// soco, tiro, voo, nado, Zenkai, desejo, absorcao, potencial destravado), e um gancho em cada um seria
	/// uma duzia de chances de esquecer o proximo. Quem pergunta e sempre a mesma linha -- "o BP de agora
	/// ja passou do limiar que ainda nao foi pago?" --, e por isso quem ja passou recebe tudo de uma vez.
	///
	/// O PACOTE SAI JUNTO: os dois contadores do livro viajam no `S2C.Skills`, e ele so sai de quem o chama.
	/// </summary>
	private void ConferirMarcosDoBp(ServerPlayer pl)
	{
		int devidos = MarcosDeBp.Devidos(pl.Ficha.BP, pl.Livro.MarcosPorBp, pl.ModDeMarcos);
		if (devidos <= 0) return;

		pl.Livro.MarcosPorBp += devidos;
		pl.Livro.Conceder(devidos);

		// A FRASE NAO DIZ O NUMERO DO PODER: o BP do proprio corpo e sigilo sem scouter.
		Avisar(pl, devidos == 1
			? "MARCO! O seu poder cruzou um limiar: +1 marco pra gastar (menu P > Learning)."
			: $"MARCOS! O seu poder cruzou {devidos} limiares: +{devidos} marcos pra gastar (menu P > Learning).");
		GD.Print($"[skills] {pl.Name}: +{devidos} marco(s) por BP (base {pl.Ficha.BP:0}, mod {pl.ModDeMarcos:0.##}) "
			   + $"-> {pl.Livro.MarcosLivres} livres / {pl.Livro.MarcosTotais} na vida");
		MandarSkills(pl);
	}

	/// <summary>
	/// O TIQUE DO EFETOR DE UM CORPO -- o corpo do laco do `TickDosNiveis`, separado pra que a bancada
	/// (`--arvoreteste`) exercite a MESMA funcao num corpo forjado (que nao passa por `EhJogador`).
	/// Devolve se algum nivel subiu.
	/// </summary>
	private bool TicarNiveisDe(ServerPlayer pl)
	{
		if (_skills == null || pl.Livro == null) return false;

		// OS MARCOS DO BP, NA MESMA CADENCIA: o original os confere no mesmo laco de stats que anda o efetor.
		ConferirMarcosDoBp(pl);

		// ============================ O QUE O BUFF DE KI FAZ POR TIQUE ============================
		// As duas linhas moram no `effector()` de skills da arvore da Mente, e as duas dependem de
		// `kibuffon` -- por isso elas rodam AQUI, na cadencia do efetor (5 Hz), e nao no tique de
		// buffs (1 Hz): a taxa de exp e a de cura seriam um quinto das do original.
		//
		//   * `if(savant.kibuffon) savant.kibuffcounter += 1` -- Ki Unlocked, `Mind.dm:133`. E a UNICA
		//     fonte do contador que treina a familia Buff Mastery. (Aquelas tres skills sao
		//     inalcancaveis no DM por um `growbranches()` escrito na arvore errada -- ver o censo --,
		//     entao hoje isto quase nunca credita; a linha existe porque a do DM existe, e o dia em
		//     que o dono consertar a arvore ela ja estara ligada.)
		//   * `if(savant.buffregen) savant.SpreadHeal(0.01)` -- Advanced Ki Circulation, `Mind.dm:517`,
		//     que so tem `buffregen` a partir do nivel 30 dela.
		if (pl.Ficha.kibuffon != 0)
		{
			pl.Niveis.CreditarPorContador("kibuffcounter", 1, pl.Ficha);
			if (pl.Ficha.buffregen != 0) pl.Combate?.Corpo.Curar(0.01);
		}

		// O ESTADO DO CORPO ENTRA NO EFETOR. Sem ele, as 122 regras de exp condicionais do
		// `niveis.json` continuariam abertas e descartadas -- entre elas as tres do
		// `Ki_Unlocked`, a raiz da arvore de Ki: 2 por tique MEDITANDO, 2 VOANDO, 1 parado.
		// Era por isso que meditar nao rendia maestria de Ki nenhuma.
		// E EM LUTA (`IsInFight`, o relogio curto do combate): a unica fonte de exp da Holy Trinity
		// (Bodybuilding.dm:176) e das artes marciais do corpo -- sem ela a Trindade nunca chegava ao
		// nivel 2 e o verb da casa escolhida nunca vinha.
		// (2026-10-16) AS DUAS FONTES DE EXP COM ESTADO PROPRIO (o Ki queimado do Full Power, o banco do gigante), ANTES do efetor:
		// o ponto deste tique conta na subida deste tique. Ver `GameServer.NiveisQueNaoSubiam.cs`.
		FontesDeExpComEstado(pl);

		List<NiveisDeSkill.Subida> subiu =
			pl.Niveis.Efetor(_rng, _skills, pl.Livro,
				new NiveisDeSkill.EstadoDoCorpo(
					Meditando: pl.Ficha.med, Voando: pl.Voando, Treinando: pl.Ficha.train,
					Lutando: pl.Ficha.IsInFight,
					// ---- os quatro do lote G13 (a arvore "Strength of Mind") ----
					// Os tres primeiros sao campos do proprio lutador; passam pelo estado porque o
					// Core nao le a ficha pra decidir CHAVE (so pra fazer CONTA -- ver `Ficha` abaixo).
					Estudando: pl.Ficha.studying != 0,
					Observando: pl.Ficha.observingnow != 0,
					ComBuffDeKi: pl.Ficha.kibuffon != 0,
					// `savant.deepmeditation` NUNCA e ligado no DM (a reforma da meditacao o deixou
					// so com os `= 0`): o `false` cravado aqui e o defeito do original, a vista.
					// Ver `RegraDeNivel.Estado.MeditacaoProfunda`.
					MeditacaoProfunda: false,
					// A FICHA: `kiratio`, `Ki/MaxKi` e a curva do `KiSkillGains` sao CONTA, nao chave.
					Ficha: pl.Ficha,
					// ---- (2026-10-16) os quatro do adendo 18: virar o corpo (a Rapid Movement) e as tres ferramentas da Cultivation ----
					Direcao: (int)pl.Facing,
					LaminaDeKi: TemBuff(pl, "Ki_Blade"), EspadaDeKi: TemBuff(pl, "Ki_Sword"),
					EscudoDeKi: _escudoAtivo.ContainsKey(pl.Id)));
		if (subiu.Count == 0) return false;

		pl.Niveis.Aplicar(pl.Ficha);
		pl.Ficha.Statify();
		pl.SigAtributos = "";

		foreach (NiveisDeSkill.Subida s in subiu)
		{
			GD.Print($"[server] {pl.Name}: {s.Nome} chegou ao nivel {s.Nivel}");
			Avisar(pl, s.Degrau is { Aviso.Length: > 0 } d
				? $"{s.Nome} — {d.Aviso}"
				: $"{s.Nome} chega ao nível {s.Nivel}.");
		}
		// o que o degrau CONCEDE e ACENDE, e o recalculo das arvores
		DepoisDaSubida(pl, subiu);
		return true;
	}

	/// <summary>
	/// DEPOIS DE UMA SUBIDA DE NIVEL: o que o degrau concede entra no livro, o que ele acende e
	/// anunciado ("You can now learn [nS.name]!", Mind.dm:54), as arvores sao recalculadas com o
	/// nivel novo (e o `destrava` do degrau) e o cliente recebe o estado. Chamado pelo `TicarNiveisDe`.
	/// </summary>
	private void DepoisDaSubida(ServerPlayer pl, List<NiveisDeSkill.Subida> subiu)
	{
		if (_skills == null) return;
		foreach (NiveisDeSkill.Subida s in subiu)
			foreach (Degrau d in s.Degraus ?? [])
				foreach (string alvo in d.Destrava)
					if (_skills.Get(alvo) is { } acesa && !pl.Livro.Sabe(alvo))
						Avisar(pl, $"voce agora pode aprender {acesa.Nome}!");

		AplicarPoderes(pl);
		AplicarEfeitos(pl);        // concede por degrau, reaplica, recalcula as arvores e manda o pacote
		HabilidadesMudaram(pl);    // um degrau pode ter concedido verb novo: o menu precisa saber
	}

	/// <summary>
	/// A ESCOLHA UNICA: `skill_escolha <typepath> <casa>`, ou so `<typepath>` pra LISTAR as casas.
	///
	/// ============================ POR QUE ELA E SEPARADA DO APRENDER ============================
	/// No DM a pergunta e um `input()` que trava o jogador dentro do `after_learn()`
	/// (`meta.dm:105`). Num servidor autoritativo nao ha "travar o jogador" -- a pergunta vira
	/// estado: a skill fica aprendida e SEM RENDER NADA ate a resposta chegar. E isso e fiel, nao
	/// concessao: os buffs do DM moram DENTRO do `switch(input(...))`, e sem resposta nenhuma casa
	/// entra.
	///
	/// O EFEITO SO EXISTE DEPOIS: `AplicarEfeitos` passa `pl.Livro.Escolhas` pro
	/// <see cref="EfeitosDeSkill"/>, e como a aplicacao e idempotente, escolher (ou trocar, se um
	/// dia isso for permitido) recalcula do zero em vez de empilhar.
	/// ==========================================================================================
	/// </summary>
	private void VerboEscolhaDeSkill(ServerPlayer pl, string arg)
	{
		if (_skills == null || pl.Livro == null) return;

		string[] p = arg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		string path = p.Length > 0 ? p[0] : "";
		Skill? s = _skills.Get(path);
		if (s == null || s.Escolhas.Length == 0) { Avisar(pl, "essa habilidade nao tem escolha nenhuma."); return; }
		if (!pl.Livro.Sabe(path)) { Avisar(pl, "voce ainda nao aprendeu isso."); return; }

		// SEM NUMERO = LISTAR. O jogador tem que poder LER as casas antes de fechar uma escolha
		// que nao volta -- e sem isto o unico jeito de saber o que cada uma faz seria adivinhar.
		if (p.Length < 2 || !int.TryParse(p[1], out int casa))
		{
			Avisar(pl, $"{s.Nome}: escolha uma linhagem.");
			for (int i = 0; i < s.Escolhas.Length; i++)
				Avisar(pl, $"   {i + 1}. {s.Escolhas[i].Rotulo} -- {ResumoDaCasa(s.Escolhas[i])}");
			return;
		}

		// A ESCOLHA E DEFINITIVA, como no DM: la o `chosen` so muda por `before_forget()`, ou seja,
		// esquecendo a skill inteira. Deixar trocar de graca transformaria os tres conjuntos num
		// menu de buff por ocasiao -- fisico pra brigar, Ki pra atirar.
		if (pl.Livro.Escolhas.ContainsKey(path)) { Avisar(pl, "voce ja escolheu, e isso nao se desfaz."); return; }

		if (!pl.Livro.Escolher(_skills, path, casa)) { Avisar(pl, "essa casa nao existe."); return; }

		Avisar(pl, $"voce escolheu: {s.Escolhas[casa - 1].Rotulo}.");
		AplicarEfeitos(pl);
	}

	/// <summary>O que uma casa da, em texto -- pro jogador poder comparar antes de decidir.</summary>
	private static string ResumoDaCasa(Escolha e)
	{
		var partes = new List<string>();
		foreach ((string campo, double v) in e.Buffs) partes.Add($"{NomesLegiveis.Campo(campo)} +{v:0.##}");
		foreach ((string campo, double v) in e.Mults) partes.Add($"{NomesLegiveis.Campo(campo)} x{v:0.##}");
		foreach ((string stat, double v) in e.Genes) partes.Add($"{stat} +{v:0.##}");
		foreach ((string campo, double v) in e.Flags) partes.Add($"{NomesLegiveis.Campo(campo)} = {v:0.##}");
		partes.AddRange(e.Verbos.Select(NomesLegiveis.Habilidade));
		return partes.Count > 0 ? string.Join(", ", partes) : "nada que o port ja entenda";
	}

	/// <summary>
	/// A RECUSA EM TEXTO, pro chat. E so a boca: o DADO e o <see cref="Veredito"/>, e e ele que a
	/// tela le (pelo `SkillBook.Avaliar` do cliente, sobre o estado que o pacote leva).
	/// </summary>
	private string Motivo(Veredito v)
	{
		Skill? s = _skills?.Get(v.Path);
		string nome = s?.Nome ?? "essa habilidade";
		return v.Motivo switch
		{
			Recusa.NaoExiste => "essa habilidade nao existe.",
			Recusa.JaSabe => "voce ja sabe isso.",
			Recusa.Desligada => $"{nome} nao acende por caminho nenhum deste port (nem pre-requisito, nem regra de arvore).",
			Recusa.ForaDoPort => $"{nome} ainda nao existe neste jogo (falta {SkillsFechadas.De(v.Path)?.Falta ?? "o sistema dela"}): ela nao se vende.",
			Recusa.SoVilao => "so um vilao aprende isso.",
			Recusa.RacaOuClasse => "sua raca ou classe nao aprende isso.",
			Recusa.SemArvore => "isso nao pende de nenhuma arvore sua -- e ensinado, nao comprado.",
			Recusa.FaltaPreRequisito => "falta pre-requisito: "
				+ string.Join(", ", v.PreReqsFaltando.Select(p => _skills?.Get(p)?.Nome ?? p)) + ".",
			Recusa.SemMarcos => $"marcos insuficientes ({v.Custo} necessarios, faltam {v.FaltamMarcos}).",
			Recusa.TierTrancado => $"{nome} e tier {v.TierDaSkill} e {_skills?.Get(v.Arvore)?.Nome ?? v.Arvore} "
				+ $"so mostra ate o tier {v.TierDaArvore}"
				+ (v.FaltaInvestir > 0 ? $" -- invista mais {v.FaltaInvestir} marco(s) nela." : "."),
			Recusa.AguardaAcendedor => $"{nome} acende quando: {v.Acendedor}.",
			Recusa.Apagada => $"{nome} foi apagada por uma regra da arvore ({v.Acendedor}).",
			_ => "nao deu.",
		};
	}

	/// <summary>
	/// `skill_esquecer <typepath>`: ESQUECE UMA SKILL -- o `attemptforget` da janela de arvores do DM (`SkillTreesWindow.dm`, modo FORGET),
	/// que chama o `refund()` (`trees.dm:93-98`) e, por ele, o `treeshrink()`. DESDE 2026-12-09 SEM O REEMBOLSO (o pedido 357; o dono:
	/// *"faca com q n de pra rembolsar milestone das skills somente se usar as esferas pra resetar as skills"*): a skill sai e a arvore
	/// encolhe como no DM, e os Marcos so voltam pelo desejo de resetar as skills (<see cref="ResetarAsSkills"/>).
	///
	/// A CASCATA E AVISADA UMA A UMA: no DM cada skill que a arvore encolhendo leva junto sai com
	/// "You don't have enough skill in [tree] to maintain [skill]!" (`trees.dm:125`). Sem o aviso
	/// o jogador esquece UMA e ve tres sumirem.
	/// </summary>
	private void VerboEsquecerSkill(ServerPlayer pl, string arg)
	{
		if (_skills == null || pl.Livro == null) return;
		string path = arg.Trim();
		Skill? s = _skills.Get(path);
		if (s == null || s.Arvore) { Avisar(pl, "essa habilidade nao existe."); return; }
		if (!pl.Livro.Sabe(path)) { Avisar(pl, $"voce nao sabe {s.Nome}."); return; }
		if (!s.Esquecivel) { Avisar(pl, $"{s.Nome} nao se esquece."); return; }
		// copia ensinada tem a propria porta (`esquecer_licao`), sem reembolso -- ver `GameServer.Ensino.cs`
		if (pl.Livro.FoiEnsinada(path)) { Avisar(pl, $"{s.Nome} foi ensinada: esqueca-a pela porta do ensino."); return; }

		// ============================ O QUE O CARGO DEU NAO SE VENDE DE VOLTA ============================
		// O reembolso devolve o `skillcost` de toda skill que nao foi ENSINADA -- e a skill que o cargo entrega
		// (`Livro.Dar`, pela `ReconciliarDadiva`) tambem nao foi comprada. O portador esquecia uma do kit, levava os
		// marcos, e o tique de 1 Hz dos cargos a devolvia ao livro: marcos sem fim, um punhado por segundo. No DM o
		// modo FORGET so devolve o que esta em `CurrentTree.investedskills` (`SkillTreesWindow.dm:33-35`), que so o
		// `fund()` da compra enche (`trees.dm:99-111`). Enquanto o cargo for dele, a skill do kit fica.
		// (Desde a lista de compradas -- `SkillBook.FoiComprada` -- o livro ja nao pagaria por ela, MENOS no save de
		// antes da lista, onde tudo o que ninguem ensinou conta como comprado. E esquecida, o tique a devolveria.)
		// ==============================================================================================
		if (!ReembolsaODoCargoDeTeste
			&& Jandirus.Core.Ranks.DadivaDeCargo.De(CargoDe(pl.Conta)).Contains(path, StringComparer.OrdinalIgnoreCase))
		{
			Avisar(pl, $"{s.Nome} veio com o seu cargo: enquanto voce o carregar ela fica -- e ela nao vale marco nenhum, porque ninguem a comprou.");
			return;
		}

		// ...E O QUE A FUSAO EMPRESTOU TAMBEM NAO (2026-10-11): as skills do passageiro entram no livro do dono
		// pelo mesmo `Livro.Dar` (`GameServer.Fusao.cs`, passo 3 do `Fundir` -- pedido do dono, nao existe no DM), e
		// o dono as esquecia por aqui levando os marcos de uma compra que nunca fez; na separacao nao havia mais o
		// que tirar dele. Uma hora de recarga, e de novo. (Os marcos o livro ja nao daria: ela nao esta entre as
		// compradas. A recusa fica porque a skill e do PASSAGEIRO -- sai na separacao, e nao pela mao do dono.)
		if (EmprestadaPelaFusao(pl, path))
		{
			Avisar(pl, $"{s.Nome} veio com a fusão: ela sai sozinha quando vocês se separarem -- e não vale marco nenhum, porque você não a comprou.");
			return;
		}

		// (2026-12-09, o pedido 357) NADA DEVOLVE MARCO AQUI -- o dono: *"faca com q n de pra rembolsar milestone das skills somente se usar
		// as esferas pra resetar as skills"*. A skill comprada se esquece como a dada: sai do livro, a arvore encolhe e o que ela sustentava
		// cai junto (`SkillBook.EsquecerSemReembolso`), e os Marcos ficam gastos -- so o desejo de resetar as skills os devolve. A cascata
		// leva so o que foi comprado (`SkillBook.FoiComprada`), menos o kit do cargo num save de antes da lista: o tique dos cargos o
		// devolveria. O jogador le por que a comprada nao devolveu, e por onde os Marcos voltam.
		bool comprada = OResetDevolve(pl, path);
		int antes = pl.Livro.MarcosLivres;
		List<string> cascata = pl.Livro.EsquecerSemReembolso(_skills, path, RacaComSangue(pl), pl.Class, p => SkillQueNinguemComprou(pl, p));
		Avisar(pl, comprada
			? $"você esquece {s.Nome}. Ela não devolve marco: os Marcos de uma skill só voltam pelo desejo de resetar as skills, nas Esferas do Dragão."
			: $"você esquece {s.Nome}. Ela não devolve marco: você não a comprou.");
		foreach (string p in cascata)
			Avisar(pl, $"sem isso voce nao sustenta {_skills.Get(p)?.Nome ?? p}, e a esquece junto.");
		GD.Print($"[server] {pl.Name} esqueceu '{s.Nome}' (sem reembolso: {pl.Livro.MarcosLivres - antes} marcos, cascata: {cascata.Count})");

		// O QUE A COMPRA TINHA SOMADO VOLTA -- o `before_forget()` (`savant.BP -= storedBP`,
		// Bodybuilding.dm:98), pra skill esquecida E pra cascata que a arvore levou junto.
		foreach (string p in cascata.Prepend(path))
		{
			Dictionary<string, double> devolveu = GanhoNaCompra.Desfazer(pl.Ficha, pl.Livro, p);
			if (devolveu.Count > 0)
				Avisar(pl, $"{_skills.Get(p)?.Nome ?? p} levou embora: " + string.Join(", ",
					devolveu.Select(kv => $"{NomesLegiveis.Campo(kv.Key)} -{kv.Value:0.##}")) + ".");
		}

		AplicarPoderes(pl);
		AplicarEfeitos(pl);   // reaplica os buffs sem a skill, recalcula as arvores e manda o pacote
	}

	/// <summary>
	/// (2026-12-09, o pedido 357) O RESET DAS SKILLS -- o efeito do desejo "Resetar as skills" (`DesejoDeResetarAsSkills`), a unica porta
	/// por onde um Marco gasto volta desde que o `skill_esquecer` parou de devolver. Esquece TODA skill que este corpo comprou com Marcos
	/// (<see cref="OResetLeva"/>) e devolve o custo de cada uma pelo `SkillBook.EsquecerEReembolsar`; o que a arvore que encolhe leva
	/// junto e do mesmo conjunto, e tambem paga. FICA o que ninguem comprou -- a ensinada, a herdada pela absorcao, a dada por admin ou
	/// degrau, a emprestada pela fusao, o kit do cargo -- e a que nao se esquece (as formas; a One Hundred e a One Training, que o dono
	/// tirou do reembolso em 2026-10-25). O que cada compra somou a ficha volta (`GanhoNaCompra.Desfazer`), como no esquecer.
	/// </summary>
	internal (List<string> Esquecidas, int Voltaram) ResetarAsSkills(ServerPlayer pl)
	{
		var esquecidas = new List<string>();
		if (_skills == null || pl.Livro == null) return (esquecidas, 0);
		int antes = pl.Livro.MarcosLivres;
		foreach (string path in OResetLeva(pl))
		{
			if (!pl.Livro.Sabe(path)) continue;   // a cascata de uma anterior ja a levou (e pagou por ela)
			esquecidas.Add(path);
			esquecidas.AddRange(pl.Livro.EsquecerEReembolsar(_skills, path, RacaComSangue(pl), pl.Class, p => SkillQueNinguemComprou(pl, p)));
		}
		foreach (string path in esquecidas)
		{
			Dictionary<string, double> devolveu = GanhoNaCompra.Desfazer(pl.Ficha, pl.Livro, path);
			if (devolveu.Count > 0)
				Avisar(pl, $"{_skills.Get(path)?.Nome ?? path} levou embora: " + string.Join(", ",
					devolveu.Select(kv => $"{NomesLegiveis.Campo(kv.Key)} -{kv.Value:0.##}")) + ".");
		}
		AplicarPoderes(pl);
		AplicarEfeitos(pl);   // reaplica os buffs sem as skills, recalcula as arvores e manda o pacote
		return (esquecidas, pl.Livro.MarcosLivres - antes);
	}

	/// <summary>
	/// (2026-12-09, o pedido 357) O QUE O RESET LEVA, em ordem: as compradas com Marcos que se esquecem -- a pergunta do
	/// <see cref="OResetDevolve"/> (comprada, nao ensinada, fora do kit do cargo). Vazia = o desejo e recusado sem gastar o pedido.
	/// </summary>
	private List<string> OResetLeva(ServerPlayer pl)
	{
		var leva = new List<string>();
		if (_skills == null || pl.Livro == null) return leva;
		foreach (string p in pl.Livro.Aprendidas)
			if (_skills.Get(p) is { Arvore: false, Esquecivel: true } && OResetDevolve(pl, p)) leva.Add(p);
		leva.Sort(StringComparer.Ordinal);
		return leva;
	}

	/// <summary>
	/// Acende os bits de <see cref="Protocol.Poder"/> que dependem de skill aprendida.
	///
	/// E o `register_html_tab("Sense")` do original virado do avesso: em vez de a skill mexer na
	/// interface, ela mexe no ESTADO, e a interface le o estado. Assim o cliente nao precisa
	/// conhecer skill nenhuma pra saber que a aba Sense existe agora.
	///
	/// ============================ O RECALCULO E DESTRUTIVO ============================
	/// `pl.Poderes` e refeito do ZERO aqui -- e tem que ser, senao um bit de uma skill esquecida
	/// ficaria aceso pra sempre. Por isso os bits CONCEDIDOS (admin) moram noutro campo e sao
	/// somados de volta no fim: eles nao vem de skill nenhuma e nao podem ser varridos junto.
	///
	/// Sem esta soma o host entrava admin e perdia o admin no mesmo login, porque `Entrar` marcava
	/// o bit ANTES de chamar este metodo. Ver `ServerPlayer.PoderesConcedidos`.
	/// ==================================================================================
	/// </summary>
	private void AplicarPoderes(ServerPlayer pl)
	{
		var p = Protocol.Poder.Nenhum;
		foreach (string path in pl.Livro.Aprendidas)
		{
			Skill? s = _skills?.Get(path);
			if (s == null) continue;
			if (s.Nome.Contains("Sense", StringComparison.OrdinalIgnoreCase)
				|| path.Contains("/sense", StringComparison.OrdinalIgnoreCase)) p |= Protocol.Poder.Sense;
		}
		// (2026-10-16) O FRAGMENTED MIND: o Corrupted Majin insano perde o Sense (*"lose the ability to use Ki Sense"*). Quem chama
		// este metodo de novo na entrada e na saida da loucura e a saga (`Enlouquecer`, `Acordar`).
		if (MenteFragmentada(pl)) p &= ~Protocol.Poder.Sense;
		pl.Poderes = p | pl.PoderesConcedidos;
		if (!TemScouter(pl)) FecharVisorScouter(pl);   // (2026-12-20, o pedido 476) mesmo se tirar e equipar entre tiques
		pl.SigAtributos = "";   // forca o proximo pacote de atributos a sair com o bit novo
	}

	/// <summary>Manda a lista de aprendidas e os marcos. Como o resto: so quando muda.</summary>
	private void MandarSkills(ServerPlayer pl, bool forcar = false)
	{
		// O BIT DE VILAO ENTRA NA ASSINATURA. Todo campo que vai no pacote precisa estar aqui, senao
		// ele so chega de carona quando outro muda -- e a promocao a vilao (que nao mexe em marco
		// nem em skill aprendida) so apareceria na tela quando o jogador comprasse a proxima coisa.
		// E a mesma familia de defeito do cache da ficha.
		// O ESTADO DAS ARVORES TAMBEM ENTRA, pelo mesmo motivo do bit de vilao: um contador que
		// subiu por NIVEL (o `kieffusionskill` do degrau 35 da Basic Ki Circulation) abre a Effusive
		// Mastery sem mexer em marco nem em skill aprendida -- e a tela so saberia na proxima compra.
		// E OS VERBS ATIVOS, pelo mesmo motivo de novo: um degrau cruzado no tique (ou a casa escolhida na
		// Trindade) concede verb sem mexer em marco, skill nem arvore -- e o botao so nasceria na proxima
		// compra. Ver `Protocol.PorEstadoDeSkills`.
		// E AS QUE NAO DEVOLVEM MARCO, idem: ganhar um cargo cujo kit traz uma skill que o personagem ja tinha
		// comprado muda a promessa do botao de esquecer sem mexer em marco, skill, arvore nem verb. Entra o RESUMO
		// (quantas + soma), e nao a lista: esta linha roda todo tique -- ver `ResumoDasSemReembolso`.
		(int semReembolso, int somaDelas) = ResumoDasSemReembolso(pl);
		string sig = $"{pl.Livro.MarcosLivres}/{pl.Livro.MarcosTotais}:{pl.Livro.Aprendidas.Count}"
				   + $":{(EhVilao(pl) ? 'v' : '-')}:{pl.Livro.AssinaturaDasArvores()}"
				   + $":{string.Join(",", TecnicasDe(pl))}:{semReembolso}/{somaDelas}";
		if (!forcar && sig == pl.SigSkills) return;
		pl.SigSkills = sig;

		pl.Peer?.Send(MontarPacoteDeSkills(pl), Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// O `--nivelteste` APLICADO: poe no nivel pedido a skill que o livro JA TEM. `so` = so esta skill (a
	/// compra que acabou de acontecer), nulo = todas as que o livro tem (o login). E o irmao do
	/// `--skillteste` pro DEGRAU, e de proposito NAO concede nada: quem concede e o `--skillteste` (no
	/// login) ou a COMPRA pelo funil -- a primeira versao dava a skill aqui, e a bancada do cliente
	/// (`--diagdegrau`) "comprou" a Trindade com zero compras, porque ela ja tinha nascido no livro. A
	/// subida de nivel em si tem bancada propria (`--arvoreteste`, `niveis`); aqui o nivel e dado pra que
	/// a pergunta seja uma so: o verb concedido vira botao e funciona?
	/// </summary>
	private void AplicarNiveisDeTeste(ServerPlayer pl, string? so = null)
	{
		if (pl.Livro == null || pl.Niveis == null) return;
		foreach ((string path, int nivel) in _niveisDeTeste)
		{
			if (so != null && !string.Equals(so, path, StringComparison.OrdinalIgnoreCase)) continue;
			if (!pl.Livro.Sabe(path)) continue;
			pl.Niveis.Por(path, nivel);
		}
	}

	/// <summary>
	/// OS BYTES DO `S2C.Skills`. Separado do envio pra que a bancada (`--arvoreteste`) possa
	/// desmontar o pacote com o leitor do CLIENTE e conferir que o que sai no fio e o que o livro tem
	/// -- um pacote que so existe dentro de um `Peer.Send` nao se confere.
	/// </summary>
	private NetDataWriter MontarPacoteDeSkills(ServerPlayer pl)
	{
		var w = Protocol.Begin(Protocol.S2C.Skills);
		w.Put(pl.Livro.MarcosTotais);
		w.Put(pl.Livro.MarcosLivres);

		// ============================ POR QUE O CLIENTE PRECISA SABER ============================
		// O menu de skills monta a lista chamando `PodeAprender(..., vilao:)` por conta propria
		// (`Client/MenuJogo.cs`), e ele passava `false` cravado. Sem este bit, um vilao veria a
		// unica skill de vilao do jogo desenhada como "so um vilao aprende isso" -- e ela seria
		// comprada com sucesso se ele clicasse assim mesmo, porque quem decide e o servidor.
		// Regra ligada de um lado e desligada do outro e pior do que regra desligada.
		// ==================================================================================
		w.Put(EhVilao(pl));

		w.Put((ushort)pl.Livro.Aprendidas.Count);
		foreach (string p in pl.Livro.Aprendidas) w.Put(p);

		// A CAUDA: o estado das arvores -- o RESULTADO do `growbranches()`, e nao os contadores -- e os
		// VERBS ATIVOS (skill + degrau + casa), a MESMA lista que o `SabeTecnica` aceita: o que o menu
		// mostra e o que o servidor executa nunca podem ser duas listas. O porque esta em
		// `Protocol.PorEstadoDeSkills`. E, no fim, AS QUE NAO DEVOLVEM MARCO ao ser esquecidas (desde o pedido 357,
		// todas -- `SkillsSemReembolso`), pra o botao da ficha nao prometer o que este servidor nao paga.
		Protocol.PorEstadoDeSkills(w, pl.Livro, TecnicasDe(pl), SkillsSemReembolso(pl),
			Jandirus.Core.Combat.ArteDeProjetil.SorteioDoKamehameha(SementeDeArte(pl)));
		return w;
	}
}
