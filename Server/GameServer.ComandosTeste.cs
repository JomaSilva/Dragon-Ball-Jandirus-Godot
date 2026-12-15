using Godot;
using Jandirus.Core.Ranks;
using Jandirus.Core.Verbos;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DOS COMANDOS DE ADMIN DO CHAT (`--comandosteste`) -- o dono (2026-11-26, o pedido 257): *"permita q adm possa usar os
/// verbs via comandos no chat assim como no minecraft /tp ... /bring ..., basicamente todos os verbs atuais e futuros tendo a opcao
/// de serem comandos no chat, o jogo vai auto completar os comandos com base no q a pessoa ja digitou, e somente outros adms podem
/// ver o aviso no chat q algum adm usou algum comando de adm, os jogadores n sabem e n devem saber"*.
///
/// TRES PARTES.
///   1. A TABELA (`Core/Verbos/ComandosDeAdmin.cs`), sem jogador nenhum: os nomes (nenhum repetido), a COBERTURA (todo comando de
///      admin que o `switch` do `VerboDeAdmin` despacha tem a sua linha -- lido do fonte, e um comando novo sem linha reprova), o
///      GABARITO (uma linha digitada por comando, e o `cmd` e o `arg` em que ela vira), a gramatica (o texto que sobra, o numero que
///      nao e numero, o numero opcional pulado, as aspas, o ultimo que leva o resto), o completar e o texto do aviso.
///   2. O AVISO, com tres clientes crus entrando pela porta -- dois admins e um jogador comum --, olhando o que CHEGOU em cada
///      conexao (`S2C.Chat`): o outro admin le "[admin] Fulano usou /heal"; quem usou nao recebe eco; o jogador nao recebe nada;
///      o que so lista nao avisa; o comando que nao existe nao avisa; quem o proprio comando rebaixou ja nao le; o texto com quebra
///      de linha nao desenha um aviso falso; e o comando de admin de fora do funil (`trn_agenda`) deixa o mesmo rastro.
///   3. (2026-11-26, o pedido 258) O QUE O JOGADOR LE QUANDO UM ADMIN AGE NELE -- o dono, perguntado se as frases antigas que contam ao
///      jogador que um admin agiu perdem essa mencao: *"Sim, tirar"*. Calado (pelo painel e pelo terminal do servidor), posto num cargo,
///      tirado dele e expulso, o Joca nao le nada que fale em admin nem o nome de quem usou o comando -- e a Bia, que so assiste, tambem
///      nao; o motivo de REGRA de uma destituicao continua sendo dito; e as frases novas saem inteiras em ingles.
///      (o pedido 259) E A MENSAGEM PARTICULAR (`/pm`), que chegava "[admin] Fulano: texto": perguntado se ela perde o "[admin]" e o
///      nome de quem mandou, o dono: *"Sim, tirar"*. O jogador le "[aviso] texto"; a copia dos outros admins continua assinada.
///
/// O QUE A BANCADA MEXE NA PASTA DE SAVES: as tres contas dela (apagadas no fim), e o `admin.log`, o `servidor.json` e o `cargos.txt`
/// (voltam ao que eram).
///
///     Godot --headless --path . --server --port 13166 --comandosteste
/// </summary>
public partial class GameServer
{
	private int _cmdOk, _cmdFalhou;
	private bool _cmdRodando, _cmdJaRodou;

	private void AfirmarCmd(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _cmdOk++; GD.Print($"[comandos]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _cmdFalhou++; GD.PrintErr($"[comandos]   FALHA {nome}   [{detalhe}]"); }
	}

	private static readonly string[] ContasDaBancadaDosComandos = ["bancada_cmd_ana", "bancada_cmd_bia", "bancada_cmd_joca"];

	/// <summary>Os comandos de admin que ficam FORA do chat de proposito: as duas listas que so alimentam o painel, e a limpeza total (a confirmacao de dois passos mora no painel).</summary>
	private static readonly string[] CmdForaDoChatDeProposito = ["admin_contas", "admin_online", "admin_limpar", "admin_limpar_ja"];

	/// <summary>Os comandos de admin que o servidor despacha FORA do funil `admin_` (cada um confere o admin por conta propria).</summary>
	private static readonly string[] CmdDeAdminForaDoFunil = ["trn_iniciar", "trn_cancelar", "trn_avancar", "trn_agenda", "trn_inscrever", "sdb_reset"];

	/// <summary>As constantes que o `switch` do `VerboDeAdmin` usa no lugar do texto do `cmd`.</summary>
	private static readonly Dictionary<string, string> CmdConstantesDoFunil = new()
	{
		["VerboDasEsferasPorJogador"] = VerboDasEsferasPorJogador,
		["VerboDosCustosDoAlem"] = VerboDosCustosDoAlem,
		["VerboDoGanhoDaSaga"] = VerboDoGanhoDaSaga,
		["VerboDoBpInicial"] = VerboDoBpInicial,   // (2026-12-08, o pedido 323)
		["VerboDoProximoMundo"] = VerboDoProximoMundo,   // (2026-12-11, o pedido 369)
	};

	/// <summary>
	/// O GABARITO: uma linha digitada por comando da tabela, e o `cmd [arg]` em que ela vira. O jogador vai pelo nome aqui: quem o
	/// troca pelo id e o cliente (`ComandosDoChat.Jogador`), depois desta leitura.
	/// </summary>
	private static readonly (string Linha, string Fio)[] CmdGabarito =
	[
		("/tp Maria", "admin_ir [Maria]"),
		("/bring Maria", "admin_trazer [Maria]"),
		("/heal", "admin_curar []"),
		("/heal Son Goku", "admin_curar [Son Goku]"),
		("/revive Maria", "admin_reviver [Maria]"),
		("/ko Maria", "admin_kb [Maria]"),
		("/kill Maria", "admin_matar [Maria]"),
		("/sendspawn Maria", "admin_spawn_alvo [Maria]"),
		("/spawn", "admin_spawn []"),
		("/assess Maria", "admin_ficha [Maria]"),
		("/boot Maria", "admin_expulsar [Maria]"),
		("/mute bancada_x", "admin_calar [bancada_x]"),
		("/milestone", "admin_marco []"),
		("/milestone 5", "admin_marco [0|5]"),
		("/milestone 5 Son Goku", "admin_marco [Son Goku|5]"),
		("/master Maria", "admin_dominar [Maria]"),
		("/form", "admin_forma []"),
		("/form ssj2", "admin_forma [0|ssj2]"),
		("/form ssj2 Maria", "admin_forma [Maria|ssj2]"),
		("/unlockki Maria", "admin_liberar_ki [Maria]"),
		("/godki Maria", "admin_godki [Maria]"),
		("/giveskill Maria Planet Destroy", "admin_skill_dar [Maria|Planet Destroy]"),
		("/takeskill Maria Planet Destroy", "admin_skill_tirar [Maria|Planet Destroy]"),
		("/giverank Maria Earth Guardian", "admin_cargo_dar [Maria|Earth Guardian]"),
		("/takerank Earth Guardian", "admin_cargo_tirar [Earth Guardian]"),
		("/takerankfrom Maria kaioshin", "admin_cargo_tirar_de [Maria|kaioshin]"),
		("/pm Maria oi, tudo bem?", "admin_pm [Maria|oi, tudo bem?]"),
		("/releasechamber Maria", "admin_sala_soltar [Maria]"),
		("/villain Maria", "admin_vilao [Maria]"),
		("/enroll Maria", "trn_inscrever [Maria]"),
		("/healall", "admin_curar_todos []"),
		("/koall", "admin_kb_todos []"),
		("/bringall", "admin_trazer_todos []"),
		("/milestoneall", "admin_marco_todos []"),
		("/milestoneall 3", "admin_marco_todos [3]"),
		("/unmuteall", "admin_descalar []"),
		("/restorescenery", "admin_consertar_cenario []"),
		("/save", "admin_salvar []"),
		("/announce ola, mundo", "admin_anunciar [ola, mundo]"),
		("/racemode", "admin_modo_racas []"),
		("/racemode aleatorio", "admin_modo_racas [aleatorio]"),
		("/ballmode ligar", "admin_esferas_jogador [ligar]"),
		("/costs", "admin_custos_alem []"),
		("/costs revive 350.000", "admin_custos_alem [revive 350.000]"),
		("/sagagain", "admin_ganho_da_saga []"),
		("/sagagain 2,5", "admin_ganho_da_saga [2.5]"),
		("/bpinicial", "admin_bp_inicial []"),
		("/bpinicial 0", "admin_bp_inicial [0]"),
		// (2026-12-11, o pedido 369) o proximo mundo: o que a proxima limpeza total faz
		("/nextworld", "admin_proximo_mundo []"),
		("/nextworld vegeta 0", "admin_proximo_mundo [vegeta 0]"),
		// (2026-12-09, os pedidos 337 e 338) a prisao da Patrulha: soltar, e a pena em minutos
		("/release Maria", "admin_soltar_preso [Maria]"),
		("/soltar Maria", "admin_soltar_preso [Maria]"),
		("/prisontime Maria", "admin_pena_do_preso [Maria]"),
		("/prisontime Maria 30", "admin_pena_do_preso [Maria|30]"),
		("/pena Maria 2,5", "admin_pena_do_preso [Maria|2.5]"),
		("/weather Nevasca", "admin_clima [Nevasca]"),
		("/weather Nevasca 0.5", "admin_clima [Nevasca|0.5]"),
		("/clearweather", "admin_clima [Limpo]"),
		("/releaseweather", "admin_clima_natural []"),
		("/weatherreport", "admin_clima_ficha []"),
		("/fullmoon", "admin_lua_cheia []"),
		("/noon", "admin_meio_dia []"),
		("/hellvillain", "admin_inferno []"),
		("/champion", "admin_campeao []"),
		("/sagas", "admin_sagas []"),
		("/sagareset freeza", "admin_saga_resetar [freeza]"),
		("/saganow freeza", "admin_saga_agora [freeza]"),
		("/sagaskip freeza", "admin_saga_pular [freeza]"),
		("/killplanet", "admin_morte_lenta []"),
		("/destroyplanet", "admin_destruir_planeta []"),
		("/abortplanet", "admin_abortar_morte []"),
		("/restoreplanet", "admin_restaurar_planeta []"),
		("/restoreplanet Earth", "admin_restaurar_planeta [Earth]"),
		("/bills", "admin_bills []"),
		("/bills avancar", "admin_bills [avancar]"),
		("/tournament", "trn_iniciar []"),
		("/tournament alem", "trn_iniciar [alem]"),
		("/tournamentskip", "trn_avancar []"),
		("/tournamentcancel", "trn_cancelar []"),
		("/tournamentschedule", "trn_agenda []"),
		("/tournamentschedule terra 1", "trn_agenda [terra 1]"),
		("/resetsuperballs", "sdb_reset []"),
		("/who", "admin_quem []"),
		("/assessall", "admin_fichas []"),
		("/races", "admin_racas []"),
		("/ips", "admin_ips []"),
		("/galaxy", "admin_galaxia []"),
		("/star", "admin_estrela []"),
		("/divineworld", "admin_mundo_divino []"),
		("/timechamber", "admin_sala_do_tempo []"),
		("/timechamber 2", "admin_sala_do_tempo [2]"),
		("/invisible", "admin_invisivel []"),
		("/promote bancada_x", "admin_promover [bancada_x]"),
		("/demote bancada_x", "admin_rebaixar [bancada_x]"),
		("/ban bancada_x", "admin_banir [bancada_x]"),
		("/pardon bancada_x", "admin_perdoar [bancada_x]"),
		("/rareclass bancada_x", "admin_classe_rara [bancada_x]"),
		// as ferramentas de teste (`GameServer.AdminFerramentas.cs`): o jogador opcional por ultimo na linha e primeiro no fio
		("/get BP", "admin_ver [0|BP]"),
		("/get BP Son Goku", "admin_ver [Son Goku|BP]"),
		("/set BP 5000", "admin_por [0|BP|5000]"),
		("/set KeepsBody sim Son Goku", "admin_por [Son Goku|KeepsBody|sim]"),
		("/bp 5000 Maria", "admin_bp [Maria|5000]"),
		("/bprecord", "admin_topbp []"),
		("/bprecord recalcular", "admin_topbp [recalcular]"),
		("/zeni -500 Maria", "admin_zeni [Maria|-500]"),
		("/giveitem Senzu", "admin_item_dar [0|Senzu|1]"),
		("/giveitem Senzu 5 Son Goku", "admin_item_dar [Son Goku|Senzu|5]"),
		("/giveitem Senzu Maria", "admin_item_dar [Maria|Senzu|1]"),
		("/removeitem Senzu 2", "admin_item_tirar [0|Senzu|2]"),
		("/planet Namek", "admin_planeta [0|Namek]"),
		("/planet Namek Maria", "admin_planeta [Maria|Namek]"),
		("/pos 12 34", "admin_tile [12 34]"),
		("/god", "admin_deus []"),
		("/god Maria", "admin_deus [Maria]"),
		("/npc", "admin_npc []"),
		("/npc cidadao", "admin_npc [cidadao]"),
		("/npc cidadao 3", "admin_npc [cidadao|3]"),
		("/delnpc alvo", "admin_npc_apagar [alvo]"),
		("/delnpcs", "admin_npcs_apagar []"),
		("/settime 18", "admin_hora [18]"),
		("/settime 7,5", "admin_hora [7.5]"),
		("/reviveall", "admin_reviver_todos []"),
	];

	/// <summary>
	/// (2026-11-26, o pedido 257, as ferramentas de teste) UMA LINHA DA TABELA POR REGUA: o nome, os outros nomes pelos quais ela se
	/// digita (os apelidos e o apelido do verb da lista), e o que cada linha digitada vira -- o `cmd [arg]`, ou o erro que a segura.
	/// </summary>
	private static readonly (string Nome, string[] Outros, (string Linha, string Fio)[] Linhas)[] CmdFerramentas =
	[
		("get", ["ver"], [("/get BP", "admin_ver [0|BP]"), ("/get BP Son Goku", "admin_ver [Son Goku|BP]"), ("/get", "(Falta: campo)")]),
		("set", ["edit", "editar"], [("/set BP 5000", "admin_por [0|BP|5000]"), ("/set KeepsBody sim Son Goku", "admin_por [Son Goku|KeepsBody|sim]"), ("/set BP", "(Falta: valor)"), ("/set", "(Falta: campo)")]),
		("bp", [], [("/bp 5000", "admin_bp [0|5000]"), ("/bp 5000 Son Goku", "admin_bp [Son Goku|5000]"), ("/bp muito", "(NaoENumero: muito)"), ("/bp", "(Falta: valor)")]),
		("bprecord", ["topbp"], [("/bprecord", "admin_topbp []"), ("/bprecord recalcular", "admin_topbp [recalcular]")]),
		("zeni", ["money"], [("/zeni 500", "admin_zeni [0|500]"), ("/zeni -500 Son Goku", "admin_zeni [Son Goku|-500]"), ("/zeni muito", "(NaoENumero: muito)"), ("/zeni", "(Falta: quanto)")]),
		("giveitem", ["give", "daritem"], [("/giveitem Senzu", "admin_item_dar [0|Senzu|1]"), ("/giveitem Senzu 5", "admin_item_dar [0|Senzu|5]"), ("/giveitem Senzu Son Goku", "admin_item_dar [Son Goku|Senzu|1]"),
										  ("/giveitem Senzu 5 Son Goku", "admin_item_dar [Son Goku|Senzu|5]"), ("/giveitem", "(Falta: item)")]),
		("removeitem", ["take", "takeitem", "tiraritem"], [("/removeitem Senzu", "admin_item_tirar [0|Senzu|1]"), ("/removeitem Senzu 2", "admin_item_tirar [0|Senzu|2]"),
														 ("/removeitem Senzu 2 Son Goku", "admin_item_tirar [Son Goku|Senzu|2]"), ("/removeitem", "(Falta: item)")]),
		("planet", ["planeta"], [("/planet Namek", "admin_planeta [0|Namek]"), ("/planet Namek Son Goku", "admin_planeta [Son Goku|Namek]"), ("/planet", "(Falta: lugar)")]),
		("pos", ["tile"], [("/pos 12 34", "admin_tile [12 34]"), ("/pos 12", "(Falta: y)"), ("/pos a 34", "(NaoENumero: a)"), ("/pos 12 b", "(NaoENumero: b)")]),
		("god", ["deus", "godmode"], [("/god", "admin_deus []"), ("/god Son Goku", "admin_deus [Son Goku]")]),
		("npc", ["spawnnpc", "criarnpc"], [("/npc", "admin_npc []"), ("/npc cidadao", "admin_npc [cidadao]"), ("/npc cidadao 3", "admin_npc [cidadao|3]"), ("/npc cidadao muitos", "(NaoENumero: muitos)")]),
		("delnpc", ["apagarnpc", "deletetargetnpc"], [("/delnpc alvo", "admin_npc_apagar [alvo]"), ("/delnpc", "(Falta: npc)")]),
		("delnpcs", ["apagarnpcs", "deleteadminnpcs"], [("/delnpcs", "admin_npcs_apagar []"), ("/delnpcs agora", "(Sobra: agora)")]),
		("settime", ["time", "hora"], [("/settime 18", "admin_hora [18]"), ("/settime 7,5", "admin_hora [7.5]"), ("/settime tarde", "(NaoENumero: tarde)"), ("/settime", "(Falta: hora)")]),
		("reviveall", ["revivertodos", "reviveeveryone"], [("/reviveall", "admin_reviver_todos []"), ("/reviveall ja", "(Sobra: ja)")]),
	];

	/// <summary>A linha digitada, como o cliente a entende antes de mandar: "cmd [arg]", ou o erro entre parenteses.</summary>
	private static string CmdVira(string linha)
	{
		LinhaLida l = ComandosDeAdmin.Ler(linha);
		return l.Comando == null ? "(nao e comando)"
			: l.Erro != ErroDeLinha.Nenhum ? $"({l.Erro}: {l.Detalhe})"
			: $"{l.Comando.Fio} [{l.Comando.ArgDoFio(l.Args)}]";
	}

	/// <summary>Os `cmd` que o `switch` do `VerboDeAdmin` despacha, lidos do fonte (sem os comentarios).</summary>
	private static List<string> CmdCasosDoFunil(string fonte, List<string> problemas)
	{
		var casos = new List<string>();
		int a = fonte.IndexOf("private bool VerboDeAdmin(", StringComparison.Ordinal);
		int b = a < 0 ? -1 : fonte.IndexOf("default: return false;", a, StringComparison.Ordinal);
		if (a < 0 || b < 0) { problemas.Add("nao achei o `switch` do `VerboDeAdmin` no fonte"); return casos; }
		foreach (string linha in fonte[a..b].Split('\n'))
		{
			int comentario = linha.IndexOf("//", StringComparison.Ordinal);
			string codigo = comentario < 0 ? linha : linha[..comentario];
			System.Text.RegularExpressions.MatchCollection lidos = System.Text.RegularExpressions.Regex.Matches(codigo, @"\bcase\s+(?:""([^""]+)""|([A-Za-z_][A-Za-z0-9_]*))\s*:");
			// O `case` QUE O LEITOR NAO ENTENDE (um `case "a" or "b":`, um `when`) nao passa calado: seria um comando sem linha que a regua nao ve
			if (lidos.Count == 0 && System.Text.RegularExpressions.Regex.IsMatch(codigo, @"\bcase\b"))
				problemas.Add($"o leitor do `switch` nao entendeu esta linha: {codigo.Trim()}");
			foreach (System.Text.RegularExpressions.Match m in lidos)
			{
				if (m.Groups[1].Success) casos.Add(m.Groups[1].Value);
				else if (CmdConstantesDoFunil.TryGetValue(m.Groups[2].Value, out string? valor)) casos.Add(valor);
				else problemas.Add($"o caso `{m.Groups[2].Value}` do `switch` e uma constante que a bancada nao conhece");
			}
		}
		return casos;
	}

	/// <summary>
	/// O QUE FALTA ENTRE O SERVIDOR E A TABELA (vazio = nada): um comando de admin do `switch` sem linha na tabela (fora os quatro de
	/// proposito), ou uma linha da tabela que manda um `cmd` que o servidor nao despacha como comando de admin.
	/// </summary>
	private static List<string> CmdProblemasDeCobertura(string fonteDoAdmin, out int quantos)
	{
		var problemas = new List<string>();
		List<string> casos = CmdCasosDoFunil(fonteDoAdmin, problemas);
		quantos = casos.Count;
		foreach (string caso in casos)
			if (Array.IndexOf(CmdForaDoChatDeProposito, caso) < 0 && !ComandosDeAdmin.Todos.Any(c => c.Fio == caso))
				problemas.Add($"`{caso}` esta no `switch` do `VerboDeAdmin` e nao tem linha na tabela");
		foreach (ComandoDeAdmin c in ComandosDeAdmin.Todos)
			if (c.Fio.StartsWith("admin_", StringComparison.Ordinal) ? !casos.Contains(c.Fio) : Array.IndexOf(CmdDeAdminForaDoFunil, c.Fio) < 0)
				problemas.Add($"/{c.Nome} manda `{c.Fio}`, que o servidor nao despacha como comando de admin");
		return problemas;
	}

	public void RodarBancadaDosComandos(int porta)
	{
		if (_cmdRodando || _cmdJaRodou) return;
		_cmdRodando = _cmdJaRodou = true;
		_cmdOk = _cmdFalhou = 0;
		GD.Print("[comandos] ================ OS COMANDOS DE ADMIN DO CHAT (dono, 2026-11-26, o pedido 257) ================");

		var ana = new ClienteCruDeTeste();    // admin: quem usa os comandos
		var bia = new ClienteCruDeTeste();    // admin: quem le o aviso
		var joca = new ClienteCruDeTeste();   // jogador comum: quem nao pode saber
		var mesa = new MesaDeClientesCrus(this, porta, ana, bia, joca);
		string contaDaAna = ContasDaBancadaDosComandos[0], contaDaBia = ContasDaBancadaDosComandos[1], contaDoJoca = ContasDaBancadaDosComandos[2];
		string? caminhoDoAdminLog = null, caminhoDoServidor = null, caminhoDosCargos = null;
		byte[]? adminLogDeAntes = null, servidorDeAntes = null, cargosDeAntes = null;
		ServerPlayer? npc = null;
		List<string>? escutaDeAntes = EscutaDeAvisos;
		try
		{
			ATabelaDosComandos();

			// ================================================================================================ 2. o aviso
			GD.Print("[comandos] -- 2) O AVISO: so os OUTROS admins leem que um admin usou um comando --");
			if (_store == null) { AfirmarCmd("(montagem) o servidor tem onde gravar as contas", false); return; }
			ApagarContasDaBancadaDosComandos();
			caminhoDoAdminLog = Path.Combine(_store.Pasta, "admin.log");
			adminLogDeAntes = File.Exists(caminhoDoAdminLog) ? File.ReadAllBytes(caminhoDoAdminLog) : null;

			// O que chegou NESTA conexao com este pedaco, e quantas linhas "[admin] ... usou" ela ja recebeu.
			static int Ouviu(ClienteCruDeTeste cli, string pedaco) => cli.Falas.Count(f => f.Texto.Contains(pedaco, StringComparison.Ordinal));
			static int Avisos(ClienteCruDeTeste cli) => cli.Falas.Count(f => f.Texto.StartsWith("[admin] ", StringComparison.Ordinal) && f.Texto.Contains(" usou ", StringComparison.Ordinal));
			void Manda(ClienteCruDeTeste cli, string cmd, string arg = "")
			{
				NetDataWriter w = Protocol.Begin(Protocol.C2S.Verbo);
				w.Put(cmd);
				w.Put(arg);
				cli.Mandar(w);
				mesa.Bombeia(() => false, 150);
			}

			ServerPlayer? corpoDaAna = mesa.EntraNoMundo(ana, contaDaAna, "CmdAna");
			bool marcou = corpoDaAna != null && PromoverAContaDaLinhaDeComando(["--server", FlagDoAdmin, contaDaAna]);
			bool saiu = mesa.SaiDoJogo(ana, contaDaAna);
			corpoDaAna = mesa.EntraNoMundo(ana, contaDaAna, "CmdAna");
			ServerPlayer? corpoDaBia = mesa.EntraNoMundo(bia, contaDaBia, "CmdBia");
			ServerPlayer? corpoDoJoca = mesa.EntraNoMundo(joca, contaDoJoca, "CmdJoca");
			mesa.TiqueEEntrega();
			bool montou = marcou && saiu && corpoDaAna != null && corpoDaBia != null && corpoDoJoca != null && EhAdmin(corpoDaAna)
						  && !EhAdmin(corpoDaBia) && !EhAdmin(corpoDoJoca);
			AfirmarCmd("(montagem) tres jogadores entraram pela porta: a Ana com a conta marcada como admin (o `--admin` de quem liga o servidor), a Bia e o Joca comuns",
					   montou, $"marcou: {marcou}; saiu e voltou: {saiu}; admin a Ana: {corpoDaAna != null && EhAdmin(corpoDaAna)}");
			if (!montou) return;

			// ---------------------------------------------------------------- quem recebe
			Manda(ana, "admin_promover", contaDaBia);
			AfirmarCmd("(montagem) a Ana promove a conta da Bia pelo comando: a Bia vira admin na hora",
					   EhAdmin(corpoDaBia!) && Ouviu(bia, "voce recebeu poderes de administrador.") == 1);
			AfirmarCmd("**QUEM ACABOU DE SER PROMOVIDO PELO COMANDO JA LE O AVISO DELE**: o aviso sai depois de o comando rodar, pra quem e admin NA HORA de mandar",
					   Ouviu(bia, $"[admin] CmdAna usou /promote {contaDaBia}") == 1, $"a Bia leu: {string.Join(" | ", bia.Falas.Select(f => f.Texto))}");

			int daBia = Avisos(bia), daAna = Avisos(ana), doJoca = Ouviu(joca, "[admin]");
			Manda(ana, "admin_curar");
			AfirmarCmd("**O OUTRO ADMIN LE QUE UM ADMIN USOU UM COMANDO**: a Ana cura a si mesma (`admin_curar`, o do botao \"Heal\") e a Bia le \"[admin] CmdAna usou /heal\" -- uma vez",
					   Ouviu(bia, "[admin] CmdAna usou /heal") == 1 && Avisos(bia) == daBia + 1, $"a Bia leu {Avisos(bia) - daBia} aviso(s)");
			AfirmarCmd("**QUEM USOU NAO RECEBE ECO**: a Ana le a resposta do comando (\"CmdAna curado.\") e nenhum aviso do proprio comando",
					   Avisos(ana) == daAna && Ouviu(ana, "CmdAna curado.") >= 1, $"avisos na Ana: {Avisos(ana) - daAna}");
			AfirmarCmd("**O JOGADOR COMUM NAO RECEBE NADA**: nenhuma linha com \"[admin]\" chegou na conexao do Joca",
					   Ouviu(joca, "[admin]") == doJoca && doJoca == 0, $"linhas com [admin] no Joca: {Ouviu(joca, "[admin]")}");

			// ---------------------------------------------------------------- o texto do aviso
			Manda(ana, "admin_ir", corpoDoJoca!.Id.ToString());
			AfirmarCmd("O AVISO DIZ O COMANDO COMO SE DIGITA, com o NOME no lugar do id que o painel manda: `admin_ir [id do Joca]` chega como \"/tp CmdJoca\" (e a Ana foi ate ele)",
					   Ouviu(bia, "[admin] CmdAna usou /tp CmdJoca") == 1 && corpoDaAna!.Pos.Equals(corpoDoJoca.Pos),
					   $"a Bia leu: {bia.Falas.LastOrDefault().Texto}");
			Manda(ana, "admin_marco", "0|2");
			AfirmarCmd("...e o id 0 (o painel sem ninguem marcado) e QUEM USOU: `admin_marco [0|2]` chega como \"/milestone 2 CmdAna\", na ordem em que se digita",
					   Ouviu(bia, "[admin] CmdAna usou /milestone 2 CmdAna") == 1, $"a Bia leu: {bia.Falas.LastOrDefault().Texto}");
			Manda(ana, "admin_ficha", "x\n[admin] CmdBia usou /ban todos");
			AfirmarCmd("**O TEXTO COM QUEBRA DE LINHA NAO DESENHA UM AVISO FALSO**: o argumento com \"\\n[admin] CmdBia usou...\" chega numa linha so, em nome de quem usou",
					   Ouviu(bia, "[admin] CmdAna usou /assess x [admin] CmdBia usou /ban todos") == 1 && !bia.Falas.Any(f => f.Texto.Contains('\n')),
					   $"a Bia leu: {bia.Falas.LastOrDefault().Texto.Replace("\n", "\\n")}");

			// ---------------------------------------------------------------- o que nao avisa
			daBia = Avisos(bia);
			Manda(ana, "admin_online");
			Manda(ana, "admin_contas");
			AfirmarCmd("**O QUE SO LISTA NAO AVISA**: as duas listas do painel (`admin_online`, `admin_contas`), que o chat e a aba pedem sozinhos, nao mandam aviso a ninguem",
					   Avisos(bia) == daBia, $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			daBia = Avisos(bia);
			Manda(ana, "admin_sagas");
			AfirmarCmd("...nem a lista das SAGAS (`admin_sagas`), que o cartao da aba pede sozinho a cada vez que se desenha",
					   Avisos(bia) == daBia && Ouviu(ana, "  saga ") >= 1, $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			daBia = Avisos(bia);
			Manda(ana, "admin_nao_existe", "x");
			AfirmarCmd("O COMANDO DE ADMIN QUE NAO EXISTE NAO AVISA: quem mandou le \"esse comando de administrador nao existe.\" e a Bia nao le nada",
					   Avisos(bia) == daBia && Ouviu(ana, "esse comando de administrador nao existe.") == 1, $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			daBia = Avisos(bia);
			daAna = Avisos(ana);
			Manda(joca, "admin_curar");
			AfirmarCmd("**O JOGADOR QUE MANDA UM COMANDO DE ADMIN NAO O RODA NEM E ANUNCIADO**: o Joca le \"isso e coisa de administrador.\" e nenhum admin recebe aviso",
					   Ouviu(joca, "isso e coisa de administrador.") == 1 && Avisos(bia) == daBia && Avisos(ana) == daAna,
					   $"avisos a mais: Bia {Avisos(bia) - daBia}, Ana {Avisos(ana) - daAna}");

			// ---------------------------------------------------------------- o id de quem ja saiu
			// (o chat completa com a lista de quem estava online quando a linha abriu: o id pode ser de quem saiu no meio)
			const string QuemSaiu = "nao ha ninguem no mundo com o id ou o nome '99999' (quem era pode ter saido).";
			foreach ((string cmd, string arg) in new[]
			{
				("admin_curar", "99999"), ("admin_reviver", "99999"), ("admin_ficha", "99999"), ("admin_dominar", "99999"),
				("admin_marco", "99999|1"), ("admin_forma", "99999|base"), ("admin_liberar_ki", "99999"), ("admin_skill_dar", "99999|x"),
				("admin_vilao", "99999"), ("admin_godki", "99999"),
			})
			{
				int recusas = Ouviu(ana, QuemSaiu);
				bool vila = corpoDaAna!.Ficha.isVillain;
				Manda(ana, cmd, arg);
				AfirmarCmd($"**O ID DE QUEM JA SAIU NAO CAI EM QUEM USA** -- `{cmd}`: a Ana le que nao ha ninguem com aquele id, e o comando nao roda nela",
						   Ouviu(ana, QuemSaiu) == recusas + 1 && corpoDaAna.Ficha.isVillain == vila, $"recusas a mais: {Ouviu(ana, QuemSaiu) - recusas}");
			}
			int curas = Ouviu(ana, "CmdAna curado.");
			Manda(ana, "admin_curar", "0");
			Manda(ana, "admin_curar", "");
			AfirmarCmd("...e VAZIO ou 0 continuam sendo quem usa: o botao sem ninguem marcado (`admin_curar [0]`) e o comando sem nome curam a Ana",
					   Ouviu(ana, "CmdAna curado.") == curas + 2, $"curas a mais: {Ouviu(ana, "CmdAna curado.") - curas}");

			// ---------------------------------------------------------------- os que ja avisam do jeito deles
			// (o modo de racas e pedido como ja esta: nada muda e nada e gravado; os custos regravam o `servidor.json` com o valor que ja
			// tinham, e a bancada devolve o arquivo no fim)
			caminhoDoServidor = Path.Combine(_store.Pasta, NomeDoArquivoDoServidor);
			servidorDeAntes = File.Exists(caminhoDoServidor) ? File.ReadAllBytes(caminhoDoServidor) : null;
			daBia = Avisos(bia);
			int doJocaNoPm = joca.Falas.Count;
			Manda(ana, "admin_pm", $"{corpoDoJoca!.Id}|oi, Joca");
			AfirmarCmd("**OS QUE JA AVISAM DO JEITO DELES NAO AVISAM EM DOBRO** -- a mensagem particular: a Bia le a copia de sempre (\"[admin] CmdAna -> CmdJoca: oi, Joca\") e nenhum \"usou /pm\"",
					   Ouviu(bia, "[admin] CmdAna -> CmdJoca: oi, Joca") == 1 && Avisos(bia) == daBia, $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			// (2026-11-26, o pedido 259) O QUE O ALVO LE: o dono, perguntado se a mensagem particular perde o "[admin]" e o nome de quem
			// mandou, respondeu *"Sim, tirar"*. O JOGO DE ANTES, medido aqui (a rodada `kd1`: esta regua sobre o jogo intocado): o Joca leu
			// "[admin] CmdAna: oi, Joca".
			List<string> leuNoPm = Desde(joca, doJocaNoPm);
			AfirmarCmd("**A MENSAGEM PARTICULAR CHEGA SEM ASSINATURA**: o Joca le \"[aviso] oi, Joca\" -- sem \"[admin]\" e sem o nome de quem mandou",
					   leuNoPm.Contains("[aviso] oi, Joca") && SemAdmin(leuNoPm), Lidas(leuNoPm));
			AfirmarCmd("(guarda) ...e quem mandou le o eco de sempre: \"[pra CmdJoca] oi, Joca\"", Ouviu(ana, "[pra CmdJoca] oi, Joca") == 1);
			// O ALVO QUE E ADMIN (a Bia, a esta altura): a resposta do dono foi tomada ao pe da letra, e a mensagem chega sem assinatura a
			// qualquer alvo. A copia assinada vai so pros OUTROS admins, entao a Bia nao le quem mandou. Medido pra ficar dito ao dono.
			int daBiaNoPm = bia.Falas.Count;
			Manda(ana, "admin_pm", $"{corpoDaBia!.Id}|oi, Bia");
			List<string> leuABiaNoPm = Desde(bia, daBiaNoPm);
			AfirmarCmd("(medido, a escolha a confirmar) QUANDO O ALVO E OUTRO ADMIN, ELE TAMBEM LE SEM ASSINATURA: a Bia le \"[aviso] oi, Bia\" e nenhuma linha com o nome da Ana",
					   EhAdmin(corpoDaBia) && leuABiaNoPm.Contains("[aviso] oi, Bia") && !leuABiaNoPm.Exists(t => t.Contains("CmdAna", StringComparison.Ordinal)), Lidas(leuABiaNoPm));
			daBia = Avisos(bia);
			Manda(ana, "admin_modo_racas", ModoDeRacas == Jandirus.Core.Races.ModoDeRacas.Aleatorio ? "aleatorio" : "padrao");
			AfirmarCmd("...o modo de racas: nenhum \"usou /racemode\"", Avisos(bia) == daBia, $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			daBia = Avisos(bia);
			int mudancas = Ouviu(bia, "[admin] CmdAna mudou os custos do Outro Mundo");
			Manda(ana, VerboDosCustosDoAlem, $"dias {CustosDoAlem.DiasDoPasse}");
			AfirmarCmd("...e os custos do Outro Mundo: a Bia le a mudanca do jeito de sempre e nenhum \"usou /costs\"",
					   Avisos(bia) == daBia && Ouviu(bia, "[admin] CmdAna mudou os custos do Outro Mundo") == mudancas + 1, $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			// (2026-12-06, o pedido 300) ...e os ganhos ate a derrota do Vegeta: PERGUNTAR (o que o cartao da aba faz sozinho) nao avisa e nao vai pro
			// `admin.log`; MUDAR vai pro log e avisa os admins do jeito do verb, sem o "usou /sagagain" em dobro. O numero mandado e o de agora: o
			// arquivo e regravado com o mesmo valor, e volta ao que era no fim.
			daBia = Avisos(bia);
			string doGanhoNoLog = "CmdAna (" + contaDaAna + ")  " + VerboDoGanhoDaSaga;
			int noLogDoGanho = LinhasDoLog(caminhoDoAdminLog, doGanhoNoLog);
			const string RespostaDoGanho = "[admin] ganhos de poder até a derrota do Vegeta na Terra: ";
			int respostasDoGanho = Ouviu(ana, RespostaDoGanho);
			Manda(ana, VerboDoGanhoDaSaga);
			AfirmarCmd("...e PERGUNTAR os ganhos ate a derrota do Vegeta (`/sagagain` sem numero, o que o cartao da aba faz sozinho): a Ana le a resposta, "
					   + "a Bia nao le aviso nenhum, e o `admin.log` nao ganha linha",
					   Ouviu(ana, RespostaDoGanho) == respostasDoGanho + 1 && Avisos(bia) == daBia && LinhasDoLog(caminhoDoAdminLog, doGanhoNoLog) == noLogDoGanho,
					   $"respostas a mais na Ana: {Ouviu(ana, RespostaDoGanho) - respostasDoGanho}; avisos a mais na Bia: {Avisos(bia) - daBia}; "
					   + $"linhas a mais no log: {LinhasDoLog(caminhoDoAdminLog, doGanhoNoLog) - noLogDoGanho}");
			daBia = Avisos(bia);
			const string MudancaDoGanho = "[admin] CmdAna mudou os ganhos de poder até a derrota do Vegeta na Terra para ";
			int mudancasDoGanho = Ouviu(bia, MudancaDoGanho);
			Manda(ana, VerboDoGanhoDaSaga, Jandirus.Core.Stats.CorteDaSaga.Porcento.ToString(System.Globalization.CultureInfo.InvariantCulture));
			AfirmarCmd("...e MUDAR os ganhos ate a derrota do Vegeta (`/sagagain` com numero): a Bia le a mudanca do jeito do verb, nenhum \"usou /sagagain\", "
					   + "e o `admin.log` guarda a linha",
					   Avisos(bia) == daBia && Ouviu(bia, MudancaDoGanho) == mudancasDoGanho + 1 && LinhasDoLog(caminhoDoAdminLog, doGanhoNoLog) == noLogDoGanho + 1,
					   $"avisos a mais na Bia: {Avisos(bia) - daBia}; mudancas a mais na Bia: {Ouviu(bia, MudancaDoGanho) - mudancasDoGanho}; "
					   + $"linhas a mais no log: {LinhasDoLog(caminhoDoAdminLog, doGanhoNoLog) - noLogDoGanho}");

			// ---------------------------------------------------------------- o /takerankfrom
			// (num cargo VAGO: o que a regua mede e a recusa, e com o defeito o comando cairia na primeira vaga ocupada -- que aqui nao ha)
			RankDef? vago = Array.Find(Cargos.Todos, r => VagasDe(r).All(v => !_tronos.TryGetValue(v, out string? dono) || dono.Length == 0));
			if (vago == null) AfirmarCmd("(montagem) ha um cargo vago pra medir o /takerankfrom", false, "todos os cargos do servidor estao ocupados");
			else
			{
				string Tronos() => string.Join(";", _tronos.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Key}={t.Value}"));
				string tronosDeAntes = Tronos();
				Manda(ana, "admin_cargo_tirar_de", $"{corpoDoJoca.Id}|{vago.Chave}");
				AfirmarCmd("**O `/takerankfrom` SO TIRA O CARGO DE QUEM FOI DITO**: o Joca nao ocupa o cargo, a Ana le que ninguem perdeu o cargo, e os tronos ficam como estavam",
						   Ouviu(ana, $"esse jogador nao ocupa {vago.Nome}: ninguem perdeu o cargo.") == 1 && Tronos() == tronosDeAntes, $"cargo: {vago.Chave}");
				Manda(ana, "admin_cargo_tirar_de", $"99999|{vago.Chave}");
				AfirmarCmd("...e com o id de quem ja saiu, tambem: \"esse jogador nao esta mais no mundo\"",
						   Ouviu(ana, "esse jogador nao esta mais no mundo: ninguem perdeu o cargo.") == 1 && Tronos() == tronosDeAntes);
			}

			// ---------------------------------------------------------------- so jogador recebe
			npc = NascerNpc("cidadao", corpoDaAna!.Zone, corpoDaAna.Pos + new Vec2(ZoneCollision.TileSize * 3, 0), 7_957_001);
			if (npc != null) { npc.PoderesConcedidos |= Protocol.Poder.Admin; npc.Poderes |= Protocol.Poder.Admin; }
			var escuta = new List<string>();
			EscutaDeAvisos = escuta;
			Manda(ana, "admin_curar");
			EscutaDeAvisos = escutaDeAntes;
			AfirmarCmd("**SO JOGADOR RECEBE O AVISO**: com um corpo sem dono carregando o bit de admin no mundo, o aviso do comando sai UMA vez -- pra Bia",
					   npc != null && EhAdmin(npc) && escuta.Count(t => t == "[admin] CmdAna usou /heal") == 1,
					   $"corpo sem dono no mundo: {npc != null}; avisos mandados: {escuta.Count(t => t.StartsWith("[admin] CmdAna usou", StringComparison.Ordinal))}");

			// ---------------------------------------------------------------- o comando de admin de fora do funil
			// (o `trn_cancelar` sem torneio rolando: passa pela porta de admin, responde "nao ha torneio rolando." e nao grava nada)
			static int LinhasDoLog(string? caminho, string pedaco) =>
				caminho != null && File.Exists(caminho) ? File.ReadAllLines(caminho).Count(l => l.Contains(pedaco, StringComparison.Ordinal)) : 0;
			daBia = Avisos(bia);
			int noLog = LinhasDoLog(caminhoDoAdminLog, "CmdAna (" + contaDaAna + ")  trn_cancelar");
			escuta = [];
			EscutaDeAvisos = escuta;
			Manda(ana, "trn_cancelar");
			EscutaDeAvisos = escutaDeAntes;
			AfirmarCmd("**O COMANDO DE ADMIN DE FORA DO FUNIL DEIXA O MESMO AVISO**: com o `trn_cancelar` da Ana (sem torneio rolando), a Bia le \"[admin] CmdAna usou /tournamentcancel\"",
					   Ouviu(bia, "[admin] CmdAna usou /tournamentcancel") == 1 && Avisos(bia) == daBia + 1, $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			AfirmarCmd("...E A MESMA LINHA NO `admin.log`: quem usou, a conta e o `cmd`",
					   LinhasDoLog(caminhoDoAdminLog, "CmdAna (" + contaDaAna + ")  trn_cancelar") == noLog + 1,
					   $"linhas a mais no log: {LinhasDoLog(caminhoDoAdminLog, "CmdAna (" + contaDaAna + ")  trn_cancelar") - noLog}");
			int daResposta = escuta.IndexOf("nao ha torneio rolando."), doAviso = escuta.IndexOf("[admin] CmdAna usou /tournamentcancel");
			AfirmarCmd("...DEPOIS DE O COMANDO RODAR, como no funil: a resposta do comando (\"nao ha torneio rolando.\") sai antes do aviso dos outros admins",
					   daResposta >= 0 && doAviso > daResposta, $"a resposta e a frase {daResposta}, o aviso a {doAviso}");
			daBia = Avisos(bia);
			noLog = LinhasDoLog(caminhoDoAdminLog, "trn_agenda");
			Manda(ana, "trn_agenda");
			AfirmarCmd("...A CONSULTA NAO DEIXA RASTRO: a agenda dos torneios sem argumento (`trn_agenda`) so mostra -- nao avisa nem vai pro `admin.log`",
					   Avisos(bia) == daBia && LinhasDoLog(caminhoDoAdminLog, "trn_agenda") == noLog,
					   $"avisos a mais na Bia: {Avisos(bia) - daBia}; linhas a mais no log: {LinhasDoLog(caminhoDoAdminLog, "trn_agenda") - noLog}");
			daBia = Avisos(bia);
			daAna = Avisos(ana);
			Manda(joca, "trn_cancelar");
			AfirmarCmd("...SO O USADO POR UM ADMIN: o `trn_cancelar` do Joca e recusado (\"isso e coisa de administrador.\") e nao avisa ninguem",
					   Avisos(bia) == daBia && Avisos(ana) == daAna && Ouviu(joca, "isso e coisa de administrador.") == 2,
					   $"avisos a mais: Bia {Avisos(bia) - daBia}, Ana {Avisos(ana) - daAna}");
			daBia = Avisos(bia);
			Manda(ana, "trn_status");
			Manda(joca, "trn_status");
			AfirmarCmd("...E SO O QUE E DE ADMIN: o `trn_status` (de qualquer jogador), usado pela Ana e pelo Joca, nao avisa ninguem",
					   Avisos(bia) == daBia && Avisos(ana) == daAna, $"avisos a mais: Bia {Avisos(bia) - daBia}, Ana {Avisos(ana) - daAna}");

			// ---------------------------------------------------------------- quem o proprio comando rebaixou
			daBia = Avisos(bia);
			Manda(ana, "admin_rebaixar", contaDaBia);
			AfirmarCmd("**QUEM O PROPRIO COMANDO REBAIXOU JA NAO LE O AVISO DELE**: a Bia perde o bit e nao recebe \"usou /demote\" -- nem os avisos seguintes",
					   !EhAdmin(corpoDaBia!) && Avisos(bia) == daBia && Ouviu(bia, "seus poderes de administrador foram retirados.") == 1,
					   $"avisos a mais na Bia: {Avisos(bia) - daBia}");
			daBia = Avisos(bia);
			Manda(ana, "admin_curar");
			AfirmarCmd("...e o comando seguinte da Ana tambem nao chega nela: a Bia agora e uma jogadora comum", Avisos(bia) == daBia, $"avisos a mais na Bia: {Avisos(bia) - daBia}");

			// ================================================================================================ 3. o jogador nao le que foi um admin
			// O dono (2026-11-26, o pedido 258), perguntado se as frases antigas que contam ao jogador que um admin agiu perdem essa mencao:
			// *"Sim, tirar"* -- a regra de fundo e a do 257 (*"os jogadores n sabem e n devem saber"*). A Ana (admin) cala o Joca, da-lhe um
			// cargo, tira e o expulsa; o que se mede e o que CHEGOU na conexao dele e na da Bia, que a esta altura e uma jogadora comum e so
			// assiste. Na expulsao a regua e o que o servidor DISSE: a frase sai na frente da queda, e o detalhe conta se ela chegou.
			// O JOGO DE ANTES, medido aqui em 2026-11-26 (a rodada `kc1`: estas reguas sobre o jogo intocado): o Joca lia "um administrador
			// te calou." (pelo painel e pelo terminal), "por decisao de um administrador, voce assume: Turtle Hermit." e "voce foi DESTITUIDO
			// de Turtle Hermit. (decisao de um administrador (CmdAna)) Todo o poder do cargo se esvai."; a Bia, "CmdJoca perdeu o cargo de
			// Turtle Hermit. (decisao de um administrador (CmdAna)) O trono esta VAGO."; e o servidor dizia "voce foi desconectado por um
			// administrador." -- que naquela rodada nao chegou na conexao do expulso (na seguinte, a `kc2`, a frase nova chegou: depende
			// de o pacote sair antes da queda).
			GD.Print("[comandos] -- 3) O JOGADOR NAO LE QUE FOI UM ADMIN: calar, dar e tirar cargo, expulsar (o pedido 258) --");
			static bool FalaDeAdmin(string t) => t.Contains("admin", StringComparison.OrdinalIgnoreCase);
			static bool SemAdmin(List<string> l) => !l.Exists(FalaDeAdmin) && !l.Exists(t => t.Contains("CmdAna", StringComparison.Ordinal));
			static List<string> Desde(ClienteCruDeTeste cli, int quantas) => [.. cli.Falas.Skip(quantas).Select(f => f.Texto)];
			static string Lidas(List<string> l) => l.Count == 0 ? "(nada)" : string.Join(" | ", l);

			// ---------------------------------------------------------------- calado
			int doJocaAte = joca.Falas.Count;
			Manda(ana, "admin_calar", corpoDoJoca.Id.ToString());
			List<string> leu = Desde(joca, doJocaAte);
			AfirmarCmd("**CALADO PELO PAINEL, O JOGADOR NAO LE QUE FOI UM ADMIN**: a Ana cala o Joca (`admin_calar`) e ele le \"voce foi calado.\" -- nada que fale em admin, nem o nome dela",
					   EstaCalado(corpoDoJoca) && leu.Contains("voce foi calado.") && SemAdmin(leu), Lidas(leu));
			doJocaAte = joca.Falas.Count;
			Manda(ana, "admin_calar", corpoDoJoca.Id.ToString());
			leu = Desde(joca, doJocaAte);
			AfirmarCmd("(guarda) ...e, descalado, ele le o de sempre: \"voce voltou a poder falar.\"",
					   !EstaCalado(corpoDoJoca) && leu.Contains("voce voltou a poder falar.") && SemAdmin(leu), Lidas(leu));
			doJocaAte = joca.Falas.Count;
			ExecutarDoTerminal($"calar {contaDoJoca}", null!);   // a arvore so serve ao `parar`, que a bancada nao digita
			mesa.Bombeia(() => false, 150);
			leu = Desde(joca, doJocaAte);
			AfirmarCmd("**...E CALADO PELO TERMINAL DO SERVIDOR, TAMBEM NAO**: o `calar <conta>` de quem liga o servidor chega ao Joca como \"voce foi calado.\"",
					   EstaCalado(corpoDoJoca) && leu.Contains("voce foi calado.") && SemAdmin(leu), Lidas(leu));
			ExecutarDoTerminal($"descalar {contaDoJoca}", null!);
			mesa.Bombeia(() => false, 150);

			// ---------------------------------------------------------------- o cargo dado e o cargo tirado
			// (um cargo de uma vaga so, vago, e que nao e o titulo em disputa -- esse tem relogio proprio)
			caminhoDosCargos = ArquivoDeCargos;
			cargosDeAntes = File.Exists(caminhoDosCargos) ? File.ReadAllBytes(caminhoDosCargos) : null;
			RankDef? cargoDoTeste = Array.Find(Cargos.Todos, r => r.Vagas == 1 && !string.Equals(r.Chave, CargoEmDisputa, StringComparison.OrdinalIgnoreCase)
																  && (!_tronos.TryGetValue(r.Chave, out string? ocupante) || ocupante.Length == 0));
			if (cargoDoTeste == null) AfirmarCmd("(montagem) ha um cargo de uma vaga so, vago, pra dar ao Joca", false, "nenhum");
			else
			{
				string nomeDoCargo = cargoDoTeste.Nome;
				int daBiaAte = bia.Falas.Count;
				doJocaAte = joca.Falas.Count;
				Manda(ana, "admin_cargo_dar", $"{corpoDoJoca.Id}|{cargoDoTeste.Chave}");
				// (2026-11-27) A ULTIMA FRASE DESTE GESTO E ESPERADA, e nao so os 150 ms do `Manda`. Lido: o `AnunciarCargo` manda a lista de
				// cargos inteira a cada jogador (`MandarCargos`, um pacote grande) e so depois sai o "voce assume". Medido: em 2 de 16 corridas
				// desta bancada (os binarios `kb3` do pedido 258 e `lb2` do 259) ela chegou depois da janela, e a regua reprovava sem defeito
				// nenhum. A frase de agora e a de antes trazem "assume"; sem frase nenhuma, a espera acaba em 3 s e a regua reprova.
				mesa.Bombeia(() => joca.Falas.Skip(doJocaAte).Any(f => f.Texto.Contains("assume", StringComparison.Ordinal)), 3000);
				leu = Desde(joca, doJocaAte);
				AfirmarCmd("**O CARGO DADO PELO ADMIN CHEGA SEM DIZER QUEM DEU**: o Joca le \"voce assume: <cargo>.\" e o anuncio de sempre (\"VOCE E O NOVO <CARGO>.\") -- nada que fale em admin, nem o nome da Ana",
						   CargoDe(corpoDoJoca) == cargoDoTeste.Chave && leu.Contains($"voce assume: {nomeDoCargo}.")
						   && leu.Contains($"VOCE E O NOVO {nomeDoCargo.ToUpperInvariant()}.") && SemAdmin(leu), $"cargo: {cargoDoTeste.Chave}; o Joca leu: {Lidas(leu)}");
				List<string> leuABia = Desde(bia, daBiaAte);
				AfirmarCmd("(guarda) ...e a Bia, que so assiste, le o anuncio de sempre: \"CmdJoca assumiu o cargo de <cargo>.\"",
						   leuABia.Contains($"CmdJoca assumiu o cargo de {nomeDoCargo}.") && SemAdmin(leuABia), Lidas(leuABia));

				int destituicoesNoLog = LinhasDoLog(caminhoDoAdminLog, $"CmdAna ({contaDaAna})  destituiu o cargo '{nomeDoCargo}'");
				daBiaAte = bia.Falas.Count;
				doJocaAte = joca.Falas.Count;
				Manda(ana, "admin_cargo_tirar_de", $"{corpoDoJoca.Id}|{cargoDoTeste.Chave}");
				leu = Desde(joca, doJocaAte);
				leuABia = Desde(bia, daBiaAte);
				AfirmarCmd("**O CARGO TIRADO PELO ADMIN TAMBEM**: o Joca le \"voce foi DESTITUIDO de <cargo>. Todo o poder do cargo se esvai.\" -- sem motivo entre parenteses, sem admin e sem o nome da Ana",
						   CargoDe(corpoDoJoca).Length == 0 && leu.Contains($"voce foi DESTITUIDO de {nomeDoCargo}. Todo o poder do cargo se esvai.") && SemAdmin(leu), Lidas(leu));
				AfirmarCmd("**...E O SERVIDOR INTEIRO LE O MESMO**: a Bia le \"CmdJoca perdeu o cargo de <cargo>. O trono esta VAGO.\" -- sem motivo, sem admin e sem o nome da Ana",
						   leuABia.Contains($"CmdJoca perdeu o cargo de {nomeDoCargo}. O trono esta VAGO.") && SemAdmin(leuABia), Lidas(leuABia));
				AfirmarCmd("(guarda) ...e quem tirou nao se perde: o `admin.log` ganha a linha da Ana (\"destituiu o cargo '<cargo>'\")",
						   LinhasDoLog(caminhoDoAdminLog, $"CmdAna ({contaDaAna})  destituiu o cargo '{nomeDoCargo}'") == destituicoesNoLog + 1,
						   $"linhas a mais no log: {LinhasDoLog(caminhoDoAdminLog, $"CmdAna ({contaDaAna})  destituiu o cargo '{nomeDoCargo}'") - destituicoesNoLog}");

				// O CONTRA-EXEMPLO: o motivo de REGRA continua sendo dito. O Joca recebe o cargo de novo e cai pela porta das missoes de
				// cargo (o `Destronar` com o motivo da negligencia, `GameServer.CargoMissoes.cs`).
				Manda(ana, "admin_cargo_dar", $"{corpoDoJoca.Id}|{cargoDoTeste.Chave}");
				daBiaAte = bia.Falas.Count;
				doJocaAte = joca.Falas.Count;
				bool caiuPelaRegra = Destronar(cargoDoTeste.Chave, "negligenciou os deveres do cargo", contaDoJoca);
				mesa.Bombeia(() => false, 150);
				leu = Desde(joca, doJocaAte);
				leuABia = Desde(bia, daBiaAte);
				AfirmarCmd("(o contra-exemplo) **O MOTIVO DE REGRA CONTINUA SENDO DITO AO EX-DONO**: destituido por negligencia (a porta das missoes de cargo), o Joca le o motivo entre parenteses",
						   caiuPelaRegra && leu.Contains($"voce foi DESTITUIDO de {nomeDoCargo}. (negligenciou os deveres do cargo) Todo o poder do cargo se esvai."), Lidas(leu));
				AfirmarCmd("(o contra-exemplo) **...E AO SERVIDOR INTEIRO**: a Bia le \"CmdJoca perdeu o cargo de <cargo>. (negligenciou os deveres do cargo) O trono esta VAGO.\"",
						   caiuPelaRegra && leuABia.Contains($"CmdJoca perdeu o cargo de {nomeDoCargo}. (negligenciou os deveres do cargo) O trono esta VAGO."), Lidas(leuABia));
			}

			// ---------------------------------------------------------------- tudo o que o jogador comum leu ate aqui
			// (antes da expulsao: a frase dela pode chegar ou nao na conexao, e esta regua nao pode depender disso)
			List<string> comAdmin = [.. joca.Falas.Select(f => f.Texto).Where(FalaDeAdmin).Distinct()];
			AfirmarCmd("**NADA DO QUE O JOGADOR COMUM LEU NESTA BANCADA FALA EM ADMIN**, fora a recusa aos comandos de admin que ELE mandou (a mensagem particular deixou de ser excecao: o pedido 259)",
					   comAdmin.TrueForAll(t => t == "isso e coisa de administrador."), Lidas(comAdmin));

			// ---------------------------------------------------------------- expulso (o ultimo gesto: o Joca cai)
			escuta = [];
			EscutaDeAvisos = escuta;
			doJocaAte = joca.Falas.Count;
			Manda(ana, "admin_expulsar", corpoDoJoca.Id.ToString());
			EscutaDeAvisos = escutaDeAntes;
			bool caiuOJoca = mesa.Bombeia(() => !joca.Conectado, 4000);
			leu = Desde(joca, doJocaAte);
			AfirmarCmd("**EXPULSO, O JOGADOR NAO LE QUE FOI UM ADMIN**: o servidor diz ao Joca \"voce foi desconectado.\" e o derruba -- e nada do que foi dito fala em administrador",
					   caiuOJoca && escuta.Contains("voce foi desconectado.") && !escuta.Exists(t => t.Contains("administrador", StringComparison.OrdinalIgnoreCase)),
					   $"o servidor disse: {Lidas(escuta)} || chegou na conexao do Joca antes da queda: {Lidas(leu)}");

			// ---------------------------------------------------------------- as frases novas, em ingles
			// (o dicionario do cliente, `Assets/Data/lingua-en.json`, lido pelo tradutor do Core: cada frase como chega na tela. Medido em
			// 2026-11-26 com o dicionario de antes: "voce foi desconectado." casava com o molde da resposta ao admin, "{0} foi desconectado.",
			// e saia "voce was disconnected."; o motivo novo ficava em portugues no meio da frase inglesa; as outras saiam em portugues)
			string caminhoDoDicionario = ProjectSettings.GlobalizePath("res://Assets/Data/lingua-en.json");
			Jandirus.Core.Lingua.Tradutor ingles = File.Exists(caminhoDoDicionario)
				? Jandirus.Core.Lingua.Tradutor.DoJson(File.ReadAllText(caminhoDoDicionario)) : Jandirus.Core.Lingua.Tradutor.Vazio;
			foreach ((string emPortugues, string emIngles) in new[]
			{
				("voce foi desconectado.", "you were disconnected."),
				("voce foi calado.", "you have been muted."),
				("voce assume: North Elder.", "you take on: North Elder."),
				("você é Aprendiz de Kaioshin de Bia.", "you are now Bia's Kaioshin Apprentice."),
				("Seu aprendizado com o Kaioshin chegou ao fim: o vínculo foi desfeito.", "Your apprenticeship with the Kaioshin has come to an end: the bond was undone."),
				("o servidor foi limpo. Tudo recomeca do zero.", "the server was wiped. Everything starts over from scratch."),
				("Ana vence a luta contra Bia (encerrada pela organizacao: decide a vida)!", "Ana wins the fight against Bia (stopped by the organizers: decided on health)!"),
				("voce foi DESTITUIDO de North Elder. Todo o poder do cargo se esvai.", "you have been STRIPPED of North Elder. All the rank's power drains away."),
				("Joca perdeu o cargo de North Elder. O trono esta VAGO.", "Joca has lost the rank of North Elder. The seat is VACANT."),
				("Manda um aviso particular a um jogador, sem dizer quem mandou.", "Sends a private notice to a player, without saying who sent it."),
			})
				AfirmarCmd($"EM INGLES, \"{emPortugues}\" sai \"{emIngles}\"", ingles.Traduzir(emPortugues) == emIngles, ingles.Traduzir(emPortugues));
			foreach ((string emPortugues, string emIngles) in new[]
			{
				("voce foi DESTITUIDO de North Elder. (negligenciou os deveres do cargo) Todo o poder do cargo se esvai.",
				 "you have been STRIPPED of North Elder. (neglected the duties of the rank) All the rank's power drains away."),
				("Joca perdeu o cargo de North Elder. (negligenciou os deveres do cargo) O trono esta VAGO.",
				 "Joca has lost the rank of North Elder. (neglected the duties of the rank) The seat is VACANT."),
			})
				AfirmarCmd($"(guarda) EM INGLES, COM O MOTIVO DE REGRA: \"{emPortugues}\" continua saindo com o motivo traduzido", ingles.Traduzir(emPortugues) == emIngles, ingles.Traduzir(emPortugues));
			// (o pedido 259) a mensagem particular usa o molde do aviso geral ("[aviso] {0}"), que leva o texto de quem escreveu CRU. O LIMITE,
			// que e o do aviso geral e fica medido: esse molde e o mais leve do dicionario, e o texto que TERMINA como uma frase do jogo casa
			// antes com o molde dela e sai traduzido. E a explicacao do `/pm` (so admin a le) diz que a mensagem chega sem assinatura.
			AfirmarCmd("(guarda) EM INGLES, A MENSAGEM PARTICULAR SAI COM O TEXTO DE QUEM ESCREVEU: \"[aviso] oi, Joca\" sai \"[notice] oi, Joca\"",
					   ingles.Traduzir("[aviso] oi, Joca") == "[notice] oi, Joca", ingles.Traduzir("[aviso] oi, Joca"));
			AfirmarCmd("(medido, o limite do molde) ...menos quando o texto termina como uma frase do jogo: \"[aviso] Joca foi calado.\" sai \"[notice] Joca has been muted.\"",
					   ingles.Traduzir("[aviso] Joca foi calado.") == "[notice] Joca has been muted.", ingles.Traduzir("[aviso] Joca foi calado."));
			string explicacaoDoPm = ComandosDeAdmin.Todos.FirstOrDefault(c => c.Nome == "pm")?.Descricao ?? "(nao ha /pm na tabela)";
			AfirmarCmd("A EXPLICACAO DO /pm DIZ AO ADMIN QUE A MENSAGEM CHEGA SEM ASSINATURA: \"Manda um aviso particular a um jogador, sem dizer quem mandou.\"",
					   explicacaoDoPm == "Manda um aviso particular a um jogador, sem dizer quem mandou.", explicacaoDoPm);
		}
		catch (Exception e)
		{
			AfirmarCmd("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			EscutaDeAvisos = escutaDeAntes;
			if (npc != null && _players.ContainsKey(npc.Id)) RemoverNpc(npc);
			mesa.Fecha();
			ApagarContasDaBancadaDosComandos();
			DevolverAPastaLgn(caminhoDoAdminLog, adminLogDeAntes, null, []);
			DevolverAPastaLgn(caminhoDoServidor, servidorDeAntes, null, []);
			// (o pedido 258) o trono que a secao 3 deu e tirou: se a bancada parou no meio com ele ocupado, ele vaga aqui -- e o arquivo volta
			foreach (string vaga in _tronos.Where(t => Array.IndexOf(ContasDaBancadaDosComandos, t.Value) >= 0).Select(t => t.Key).ToList()) Desocupar(vaga);
			DevolverAPastaLgn(caminhoDosCargos, cargosDeAntes, null, []);
			_cmdRodando = false;
			GD.Print($"[comandos] ================ {_cmdOk} OK, {_cmdFalhou} FALHA(S) ================");
		}
	}

	private void ApagarContasDaBancadaDosComandos()
	{
		if (_store == null) return;
		foreach (string conta in ContasDaBancadaDosComandos)
			foreach (string sufixo in new[] { ".json", ".json.tmp" })
				try
				{
					string caminho = Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + sufixo);
					if (File.Exists(caminho)) File.Delete(caminho);
				}
				catch (Exception e) { GD.PushWarning($"[comandos] nao apaguei '{conta}{sufixo}': {e.Message}"); }
	}

	/// <summary>A primeira metade: a tabela, a gramatica, o completar e o texto do aviso -- sem jogador nenhum.</summary>
	private void ATabelaDosComandos()
	{
		GD.Print("[comandos] -- 1) A TABELA: os nomes, a cobertura, o gabarito, a gramatica, o completar e o texto do aviso --");

		// ---------------------------------------------------------------- os nomes
		var nomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var repetidos = new List<string>();
		foreach (ComandoDeAdmin c in ComandosDeAdmin.Todos)
			foreach (string n in c.Nomes)
				if (!nomes.TryAdd(n, c.Nome)) repetidos.Add($"/{n} (de /{nomes[n]} e de /{c.Nome})");
		AfirmarCmd("NENHUM NOME DE COMANDO SE REPETE (o nome, os apelidos e os apelidos dos verbs da lista), e todos sao so letras minusculas e numeros",
				   repetidos.Count == 0 && nomes.Keys.All(n => n.Length > 0 && n.All(char.IsAsciiLetterOrDigit) && n == n.ToLowerInvariant()),
				   $"{ComandosDeAdmin.Todos.Count} comandos, {nomes.Count} nomes; repetidos: {string.Join(", ", repetidos)}");
		AfirmarCmd("todo `cmd` da tabela cabe nas 24 letras com que o servidor le o nome de um verbo, e nenhum comando se chama eu, me, alvo ou target",
				   ComandosDeAdmin.Todos.All(c => c.Fio.Length is > 0 and <= 24)
				   && !nomes.Keys.Any(n => ComandosDeAdmin.Eu.Contains(n) || ComandosDeAdmin.Alvo.Contains(n)));
		AfirmarCmd("em nenhum comando um argumento obrigatorio vem depois de um opcional",
				   ComandosDeAdmin.Todos.All(c => { bool opcional = false; foreach (ArgumentoDeComando a in c.Argumentos) { if (a.Opcional) opcional = true; else if (opcional) return false; } return true; }));

		// ---------------------------------------------------------------- a cobertura
		string caminho = ProjectSettings.GlobalizePath("res://Server/GameServer.Admin.cs");
		string fonte = File.Exists(caminho) ? File.ReadAllText(caminho) : "";
		List<string> faltas = CmdProblemasDeCobertura(fonte, out int casos);
		AfirmarCmd("**TODO COMANDO DE ADMIN DO SERVIDOR TEM A SUA LINHA NA TABELA** (o `switch` do `VerboDeAdmin`, lido do fonte; de fora so as duas listas do painel e a limpeza total), e toda linha manda um `cmd` que o servidor despacha",
				   casos >= 60 && faltas.Count == 0, $"{casos} casos no switch; faltas: {string.Join("; ", faltas)}");
		string comUmNovo = fonte.Replace("default: return false;", "case \"admin_do_futuro\": AdminDoFuturo(pl); break;\n\t\t\tdefault: return false;", StringComparison.Ordinal);
		List<string> comFalta = CmdProblemasDeCobertura(comUmNovo, out _);
		AfirmarCmd("(defeito injetado: um comando novo no `switch`, sem linha na tabela) a regua REPROVA, e diz qual",
				   comFalta.Count == 1 && comFalta[0].Contains("admin_do_futuro", StringComparison.Ordinal), string.Join("; ", comFalta));
		string comUmOu = fonte.Replace("default: return false;", "case \"admin_x\" or \"admin_y\": AdminDoFuturo(pl); break;\n\t\t\tdefault: return false;", StringComparison.Ordinal);
		List<string> naoLido = CmdProblemasDeCobertura(comUmOu, out _);
		AfirmarCmd("(defeito injetado: um `case \"admin_x\" or \"admin_y\":`, que o leitor do `switch` nao sabe ler) a regua REPROVA em vez de pular a linha calada",
				   naoLido.Count == 1 && naoLido[0].Contains("nao entendeu", StringComparison.Ordinal), string.Join("; ", naoLido));
		AfirmarCmd("OS DE FORA DO FUNIL sao os seis de admin (`trn_iniciar`, `trn_cancelar`, `trn_avancar`, `trn_agenda`, `trn_inscrever`, `sdb_reset`) e so eles: os de jogador (`trn_participar`, `sdb_status`) e os do funil (`admin_curar`) nao",
				   CmdDeAdminForaDoFunil.All(ComandosDeAdmin.ForaDoFunil) && !ComandosDeAdmin.ForaDoFunil("trn_participar") && !ComandosDeAdmin.ForaDoFunil("trn_status")
				   && !ComandosDeAdmin.ForaDoFunil("sdb_status") && !ComandosDeAdmin.ForaDoFunil("admin_curar") && !ComandosDeAdmin.ForaDoFunil("knockback"));

		// ---------------------------------------------------------------- o gabarito
		List<string> erradas = [.. CmdGabarito.Where(g => CmdVira(g.Linha) != g.Fio).Select(g => $"{g.Linha} -> {CmdVira(g.Linha)} (esperado: {g.Fio})")];
		List<string> semLinha = [.. ComandosDeAdmin.Todos.Where(c => !CmdGabarito.Any(g => ComandosDeAdmin.Ler(g.Linha).Comando == c)).Select(c => "/" + c.Nome)];
		AfirmarCmd($"**O GABARITO**: {CmdGabarito.Length} linhas digitadas viram o `cmd` e o `arg` que o servidor espera, e todo comando da tabela tem ao menos uma linha nele",
				   erradas.Count == 0 && semLinha.Count == 0, $"erradas: {string.Join("; ", erradas)}; sem linha: {string.Join(", ", semLinha)}");
		(string Linha, string Fio)[] semNome =
		[
			("/revive", "admin_reviver []"), ("/assess", "admin_ficha []"), ("/master", "admin_dominar []"), ("/unlockki", "admin_liberar_ki []"),
			("/godki", "admin_godki []"), ("/villain", "admin_vilao []"), ("/milestone", "admin_marco []"), ("/form", "admin_forma []"),
			("/bring", "(Falta: jogador)"), ("/ko", "(Falta: jogador)"), ("/kill", "(Falta: jogador)"), ("/boot", "(Falta: jogador)"),
			("/sendspawn", "(Falta: jogador)"), ("/releasechamber", "(Falta: jogador)"), ("/enroll", "(Falta: jogador)"),
			("/giveskill", "(Falta: jogador)"), ("/pm", "(Falta: jogador)"), ("/mute", "(Falta: jogador ou conta)"),
		];
		List<string> semNomeErradas = [.. semNome.Where(g => CmdVira(g.Linha) != g.Fio).Select(g => $"{g.Linha} -> {CmdVira(g.Linha)} (esperado: {g.Fio})")];
		AfirmarCmd("O JOGADOR OPCIONAL E O OBRIGATORIO de cada comando: sem nome, os de \"(sem nome: voce)\" mandam o `arg` vazio, e os que pedem um jogador nao sao mandados",
				   semNomeErradas.Count == 0, string.Join("; ", semNomeErradas));
		AfirmarCmd("**O NUMERO COM VIRGULA VIAJA COM PONTO**: \"/weather Nevasca 0,5\" manda \"Nevasca|0.5\" (o servidor le numero com ponto, e ignorava calado o que nao lia) -- e so a virgula decimal: o texto livre e o numero com ponto ficam como vieram",
				   CmdVira("/weather Nevasca 0,5") == "admin_clima [Nevasca|0.5]" && CmdVira("/tournamentschedule terra 0,5") == "trn_agenda [terra 0.5]"
				   && CmdVira("/costs revive 350.000") == "admin_custos_alem [revive 350.000]" && CmdVira("/announce custa 0,5 zeni") == "admin_anunciar [custa 0,5 zeni]",
				   $"{CmdVira("/weather Nevasca 0,5")}; {CmdVira("/tournamentschedule terra 0,5")}");

		AfirmarCmd("A MONTAGEM DO `arg` -- SEM NENHUM ARGUMENTO ELE VAI VAZIO (o que o servidor ja le como \"mostre\" ou \"em quem usa\"): \"/milestone\" e \"/form\" nao mandam o padrao de ninguem",
				   CmdVira("/milestone") == "admin_marco []" && CmdVira("/form") == "admin_forma []" && CmdVira("/costs") == "admin_custos_alem []", $"{CmdVira("/milestone")}; {CmdVira("/form")}");
		AfirmarCmd("...O OPCIONAL QUE FALTOU LEVA O PADRAO DELE quando outro veio: \"/milestone 5\" e \"0|5\" e \"/form ssj2\" e \"0|ssj2\" (o 0 e quem usa)",
				   CmdVira("/milestone 5") == "admin_marco [0|5]" && CmdVira("/form ssj2") == "admin_forma [0|ssj2]", $"{CmdVira("/milestone 5")}; {CmdVira("/form ssj2")}");
		AfirmarCmd("...O OPCIONAL QUE FALTOU NO FIM NAO DEIXA SEPARADOR SOBRANDO: \"/weather Nevasca\" e so \"Nevasca\"",
				   CmdVira("/weather Nevasca") == "admin_clima [Nevasca]" && CmdVira("/costs revive") == "admin_custos_alem [revive]", $"{CmdVira("/weather Nevasca")}; {CmdVira("/costs revive")}");
		AfirmarCmd("...E OS PEDACOS VAO NA ORDEM DO FIO, que nem sempre e a de digitar: \"/form ssj2 Maria\" e \"Maria|ssj2\"",
				   CmdVira("/form ssj2 Maria") == "admin_forma [Maria|ssj2]" && CmdVira("/giveskill Maria Kamehameha") == "admin_skill_dar [Maria|Kamehameha]", CmdVira("/form ssj2 Maria"));
		// (2026-12-06, o pedido 300) o comando da porcentagem dos ganhos ate a derrota do Vegeta
		AfirmarCmd("(o pedido 300) **O /sagagain**: sem nada pergunta os ganhos ate a derrota do Vegeta; com o numero muda (a virgula viaja como ponto); "
				   + "e o que nao e numero nao sai",
				   CmdVira("/sagagain") == "admin_ganho_da_saga []" && CmdVira("/sagagain 2,5") == "admin_ganho_da_saga [2.5]"
				   && CmdVira("/sagagain 0.5") == "admin_ganho_da_saga [0.5]" && CmdVira("/sagagain muito") == "(NaoENumero: muito)",
				   $"{CmdVira("/sagagain")}; {CmdVira("/sagagain 2,5")}; {CmdVira("/sagagain 0.5")}; {CmdVira("/sagagain muito")}");
		// (2026-12-08, o pedido 323) o comando do BP inicial de raca e classe
		AfirmarCmd("(o pedido 323) **O /bpinicial**: sem nada pergunta o BP inicial de raca e classe; \"1\" liga e \"0\" desliga; e o que nao "
				   + "e 1 nem 0 chega ao verb como veio (a tabela nao filtra a opcao: quem recusa e o `admin_bp_inicial`, a C21 da "
				   + "`--custosalemteste`)",
				   CmdVira("/bpinicial") == "admin_bp_inicial []" && CmdVira("/bpinicial 1") == "admin_bp_inicial [1]"
				   && CmdVira("/bpinicial 0") == "admin_bp_inicial [0]" && CmdVira("/bpinicial talvez") == "admin_bp_inicial [talvez]",
				   $"{CmdVira("/bpinicial")}; {CmdVira("/bpinicial 1")}; {CmdVira("/bpinicial 0")}; {CmdVira("/bpinicial talvez")}");

		// ---------------------------------------------------------------- a gramatica
		AfirmarCmd("O NOME nao distingue maiusculas, o apelido e o apelido do verb da lista caem no mesmo comando, e o que nao e comando devolve nulo",
				   CmdVira("/TP Maria") == "admin_ir [Maria]" && CmdVira("/ir Maria") == "admin_ir [Maria]" && CmdVira("/gototarget Maria") == "admin_ir [Maria]"
				   && CmdVira("/naoexiste x") == "(nao e comando)" && !ComandosDeAdmin.EhComando("/") && !ComandosDeAdmin.EhComando("/ tp") && !ComandosDeAdmin.EhComando("oi"));
		AfirmarCmd("**O COMANDO SEM ARGUMENTO RECUSA O TEXTO QUE SOBRA**: \"/destroyplanet Namek\" nao explode o planeta de quem digitou, e \"/clearweather agora\" nao limpa o ceu",
				   CmdVira("/destroyplanet Namek") == "(Sobra: Namek)" && CmdVira("/clearweather agora") == "(Sobra: agora)" && CmdVira("/save  ") == "admin_salvar []",
				   $"{CmdVira("/destroyplanet Namek")}; {CmdVira("/clearweather agora")}");
		AfirmarCmd("FALTA O OBRIGATORIO: \"/tp\" e \"/weather\" nao sao mandados, e dizem o que falta",
				   CmdVira("/tp") == "(Falta: jogador)" && CmdVira("/weather") == "(Falta: clima)" && CmdVira("/pm Maria") == "(Falta: mensagem)");
		AfirmarCmd("**O NUMERO QUE NAO E NUMERO E RECUSADO**: \"/weather Nevasca forte\" e \"/milestoneall dez\" nao sao mandados",
				   CmdVira("/weather Nevasca forte") == "(NaoENumero: forte)" && CmdVira("/milestoneall dez") == "(NaoENumero: dez)" && CmdVira("/timechamber x") == "(NaoENumero: x)");
		LinhaLida pulada = ComandosDeAdmin.Ler("/milestone Goku");
		AfirmarCmd("**O NUMERO OPCIONAL PODE SER PULADO**: em \"/milestone Goku\" a vaga do numero fica vazia e o \"Goku\" e o JOGADOR",
				   pulada.Erro == ErroDeLinha.Nenhum && pulada.Args.Length == 2 && pulada.Args[0].Length == 0 && pulada.Args[1] == "Goku",
				   $"{pulada.Erro}: {string.Join("|", pulada.Args)}");
		AfirmarCmd("...e por isso \"/milestone Son Goku\" e UM marco pro Son Goku (o padrao do numero), e nao \"Son\" marcos pra quem digitou",
				   CmdVira("/milestone Son Goku") == "admin_marco [Son Goku|1]", CmdVira("/milestone Son Goku"));
		AfirmarCmd("O ULTIMO ARGUMENTO LEVA O RESTO DA LINHA: o nome com espaco no fim nao pede aspas",
				   CmdVira("/tp Son Goku") == "admin_ir [Son Goku]" && CmdVira("/takerank Earth Guardian") == "admin_cargo_tirar [Earth Guardian]", CmdVira("/tp Son Goku"));
		AfirmarCmd("AS ASPAS JUNTAM o pedaco com espaco que nao esta no fim -- e saem dele",
				   CmdVira("/pm \"Son Goku\" oi") == "admin_pm [Son Goku|oi]" && CmdVira("/takerankfrom \"Son Goku\" kaioshin") == "admin_cargo_tirar_de [Son Goku|kaioshin]",
				   CmdVira("/pm \"Son Goku\" oi"));
		AfirmarCmd("A ASPA QUE NAO FECHOU nao fica no nome: \"/tp \\\"Son Goku\" (sem a de fechar) e o Son Goku",
				   CmdVira("/tp \"Son Goku") == "admin_ir [Son Goku]" && CmdVira("/giveskill \"Son Goku") == "(Falta: skill)", CmdVira("/tp \"Son Goku"));
		AfirmarCmd("O QUE PARECE NUMERO: com sinal, comecando pelo ponto e com expoente -- e o que nao parece",
				   ComandosDeAdmin.PareceNumero("-1") && ComandosDeAdmin.PareceNumero("+2,5") && ComandosDeAdmin.PareceNumero(".5") && ComandosDeAdmin.PareceNumero("1e3")
				   && ComandosDeAdmin.PareceNumero("2E-3") && !ComandosDeAdmin.PareceNumero("abc") && !ComandosDeAdmin.PareceNumero("1x") && !ComandosDeAdmin.PareceNumero("-")
				   && !ComandosDeAdmin.PareceNumero("e3") && !ComandosDeAdmin.PareceNumero(""));
		AfirmarCmd("O TEXTO LIVRE DO FIM FICA COMO VEIO, com as aspas dele: a mensagem e o aviso nao perdem as aspas",
				   CmdVira("/pm Maria \"oi\" tudo bem") == "admin_pm [Maria|\"oi\" tudo bem]" && CmdVira("/announce \"x\"") == "admin_anunciar [\"x\"]");

		// ---------------------------------------------------------------- o completar
		string[] online = ["Maria", "Mario", "Son Goku", "Joao"];
		IEnumerable<ValorDeArgumento> Valores(ArgumentoDeComando a) => (a.Tipo switch
		{
			TipoDeArgumento.Jogador => ComandosDeAdmin.Eu.Take(1).Concat(online),
			TipoDeArgumento.Clima => ["Limpo", "Nublado", "Chuva", "Nevasca", "Neblina"],
			TipoDeArgumento.Forma => ["base", "ssj", "ssj2", "ssj3"],
			TipoDeArgumento.Opcao => a.Opcoes,
			TipoDeArgumento.Skill => ["Kamehameha", "Solar Flare"],
			_ => (IEnumerable<string>)[],
		}).Select(v => new ValorDeArgumento(v));
		string Completa(string linha) => string.Join("|", ComandosDeAdmin.Sugerir(linha, ComandosDeAdmin.Todos, Valores).Select(s => s.Linha));

		AfirmarCmd("**COMPLETA O NOME DO COMANDO**: \"/tourn\" traz os nomes que comecam com \"tourn\", em ordem alfabetica (e nao na da tabela), cada um ja com o espaco do argumento, se leva algum",
				   Completa("/tourn") == "/tournament |/tournamentcancel|/tournamentschedule |/tournamentskip", $"/tourn: {Completa("/tourn")}");
		AfirmarCmd("...com menos de tres letras so vale o que COMECA com o digitado: \"/tp\" traz so o \"/tp \", e nao o \"/abortplanet\"",
				   Completa("/tp") == "/tp ", $"/tp: {Completa("/tp")}");
		AfirmarCmd("...o APELIDO so aparece quando nenhum nome casa (\"/toggle\" traz \"/toggleinvisible\"), e o que so CONTEM o digitado, a partir de tres letras (\"/planet\" traz o \"/abortplanet\")",
				   Completa("/toggle") == "/toggleinvisible" && Completa("/planet").Contains("/abortplanet", StringComparison.Ordinal)
				   && Completa("/ir").Split('|')[0] == "/ir ", $"/toggle: {Completa("/toggle")}; /planet: {Completa("/planet")}");
		List<ComandoDeAdmin> comUmVerb = [.. ComandosDeAdmin.Todos, new ComandoDeAdmin("torneioagenda", "", "(bancada) o comando automatico de um verb da lista") { Verbos = ["Torneio: Agenda"] }];
		string comOVerb = string.Join("|", ComandosDeAdmin.Sugerir("/t", comUmVerb, Valores, 20).Select(s => s.Linha));
		AfirmarCmd("...e o comando AUTOMATICO de um verb da lista (o apelido do verb: \"/torneioagenda\") fica ATRAS dos nomes da tabela: os verbs sao muitos, e na frente esconderiam o \"/tournament\"",
				   comOVerb.StartsWith("/takerank |/takerankfrom |/takeskill |/timechamber |/tournament |/tournamentcancel|/tournamentschedule |/tournamentskip|", StringComparison.Ordinal)
				   && comOVerb.Contains("|/torneioagenda", StringComparison.Ordinal), comOVerb);
		AfirmarCmd("...O TETO: a barra sozinha traz oito sugestoes (as oito primeiras), e \"/t\" tambem",
				   ComandosDeAdmin.Sugerir("/", ComandosDeAdmin.Todos, Valores).Count == 8 && ComandosDeAdmin.Sugerir("/t", ComandosDeAdmin.Todos, Valores).Count == 8);
		AfirmarCmd("...e a fala comum, o comando que nao existe e o comando sem argumento nao tem o que sugerir",
				   Completa("oi") == "" && Completa("/naoexiste ") == "" && Completa("/save ") == "");
		AfirmarCmd("**COMPLETA O ARGUMENTO**: depois de \"/tp \" vem quem esta online (\"eu\" primeiro); \"/tp ma\" traz Maria e Mario; \"/tp go\" acha no meio do nome",
				   Completa("/tp ") == "/tp eu|/tp Maria|/tp Mario|/tp Son Goku|/tp Joao" && Completa("/tp ma") == "/tp Maria|/tp Mario" && Completa("/tp go") == "/tp Son Goku"
				   && Completa("/tp Son G") == "/tp Son Goku", $"/tp ma: {Completa("/tp ma")}; /tp go: {Completa("/tp go")}");
		AfirmarCmd("...o nome com espaco, FORA do fim da linha, sai entre aspas e com o espaco do argumento seguinte; o texto livre nao tem o que sugerir",
				   Completa("/pm so") == "/pm \"Son Goku\" " && Completa("/pm \"Son G") == "/pm \"Son Goku\" " && Completa("/pm Maria ") == "", $"/pm so: {Completa("/pm so")}");
		AfirmarCmd("...os valores de cada tipo: os climas, as formas e as opcoes do proprio comando (as que comecam com o digitado, depois as que o contem)",
				   Completa("/weather ne") == "/weather Nevasca |/weather Neblina " && Completa("/form ss") == "/form ssj |/form ssj2 |/form ssj3 "
				   && Completa("/bills a") == "/bills avancar|/bills aclimatar|/bills estado|/bills casa|/bills reiniciar",
				   $"/weather ne: {Completa("/weather ne")}; /bills a: {Completa("/bills a")}");
		AfirmarCmd("...O VALOR QUE NAO E O ULTIMO LEVA O ESPACO DO ARGUMENTO SEGUINTE (\"/costs re\" vira \"/costs revive \"); o ultimo, nao (\"/racemode al\" vira \"/racemode aleatorio\")",
				   Completa("/costs re") == "/costs revive " && Completa("/racemode al") == "/racemode aleatorio", $"\"{Completa("/costs re")}\"; \"{Completa("/racemode al")}\"");
		AfirmarCmd("...e o numero opcional pulado tambem no completar: \"/milestone ma\" completa o JOGADOR, e \"/milestone 5 ma\" tambem",
				   Completa("/milestone ma") == "/milestone Maria|/milestone Mario" && Completa("/milestone 5 ma") == "/milestone 5 Maria|/milestone 5 Mario"
				   && Completa("/form ssj2 ma") == "/form ssj2 Maria|/form ssj2 Mario", $"/milestone ma: {Completa("/milestone ma")}");
		AfirmarCmd("...e o numero pulado antes de um nome com ESPACO: \"/milestone Son G\" completa o jogador \"Son Goku\" (o \"Son\" nao fecha a vaga do numero)",
				   Completa("/milestone Son G") == "/milestone Son Goku", Completa("/milestone Son G"));
		AfirmarCmd("**O NUMERO OPCIONAL AINDA VAZIO SUGERE O ARGUMENTO SEGUINTE**: \"/milestone \" ja traz os jogadores (e nao um painel vazio); com o numero escrito, \"/milestone 5 \" tambem",
				   Completa("/milestone ") == "/milestone eu|/milestone Maria|/milestone Mario|/milestone Son Goku|/milestone Joao"
				   && Completa("/milestone 5 ") == "/milestone 5 eu|/milestone 5 Maria|/milestone 5 Mario|/milestone 5 Son Goku|/milestone 5 Joao" && Completa("/milestone 5") == "",
				   $"/milestone : {Completa("/milestone ")}; /milestone 5: \"{Completa("/milestone 5")}\"");
		AfirmarCmd("...e o pedaco FECHADO POR ASPAS, ainda sem o espaco depois dele, ja sugere o argumento seguinte -- com o espaco junto",
				   Completa("/giveskill \"Son Goku\"") == "/giveskill \"Son Goku\" Kamehameha|/giveskill \"Son Goku\" Solar Flare"
				   && Completa("/giveskill \"Son Goku\" so") == "/giveskill \"Son Goku\" Solar Flare", Completa("/giveskill \"Son Goku\""));
		string[] muitos = [.. Enumerable.Range(1, 12).Select(i => "Jogador" + i)];
		AfirmarCmd("...O TETO VALE PROS VALORES: com doze jogadores online, \"/tp \" mostra os oito primeiros",
				   ComandosDeAdmin.Sugerir("/tp ", ComandosDeAdmin.Todos, _ => muitos.Select(v => new ValorDeArgumento(v))).Count == 8
				   && ComandosDeAdmin.Sugerir("/tp jogador1", ComandosDeAdmin.Todos, _ => muitos.Select(v => new ValorDeArgumento(v))).Count == 4);

		// (as ferramentas de teste) cada linha nova da tabela, numa regua so dela: o que as linhas digitadas viram, e os outros nomes
		foreach ((string nome, string[] outros, (string Linha, string Fio)[] linhas) in CmdFerramentas)
		{
			List<string> tortas = [.. linhas.Where(l => CmdVira(l.Linha) != l.Fio).Select(l => $"{l.Linha} -> {CmdVira(l.Linha)} (esperado: {l.Fio})")];
			List<string> semNomeDela = [.. outros.Where(o => ComandosDeAdmin.Achar(o)?.Nome != nome)];
			AfirmarCmd($"A FERRAMENTA /{nome}: as linhas digitadas viram o `cmd` e o `arg` dela (ou o erro que a segura)" + (outros.Length > 0 ? $", e ela tambem atende por {string.Join(", ", outros.Select(o => "/" + o))}" : ""),
					   ComandosDeAdmin.Achar(nome)?.Nome == nome && tortas.Count == 0 && semNomeDela.Count == 0, $"tortas: {string.Join("; ", tortas)}; nomes que nao sao dela: {string.Join(", ", semNomeDela)}");
		}
		// (as ferramentas de teste) os tipos novos de argumento, com as listas do Core -- as mesmas que o cliente da ao chat
		IEnumerable<ValorDeArgumento> DasFerramentas(ArgumentoDeComando a) => a.Tipo switch
		{
			TipoDeArgumento.Campo => CamposDaFicha.Legiveis.Select(n => new ValorDeArgumento(n)),
			TipoDeArgumento.CampoEditavel => CamposDaFicha.Editaveis.Select(n => new ValorDeArgumento(n)),
			TipoDeArgumento.Lugar => LugaresDoAdmin.Todos.Select(n => new ValorDeArgumento(n)),
			TipoDeArgumento.Item => ItensDoAdmin.Todos.Select(i => new ValorDeArgumento(i.Id, i.Nome)),
			TipoDeArgumento.Molde => [new ValorDeArgumento("cidadao", "Habitante"), new ValorDeArgumento("soldado_do_freeza", "Soldado do Freeza")],
			_ => Valores(a),
		};
		string[] Ferramenta(string linha) => [.. ComandosDeAdmin.Sugerir(linha, ComandosDeAdmin.Todos, DasFerramentas).Select(s => s.Linha)];
		AfirmarCmd("**O \"/set \" COMPLETA OS CAMPOS QUE SE ESCREVEM**, os de base na frente (o BP primeiro) -- e a vida, que e travada, ele nao oferece",
				   string.Join("|", Ferramenta("/set ")).StartsWith("/set BP |/set BPMod |/set BPadd |", StringComparison.Ordinal) && !Ferramenta("/set hp").Contains("/set HP "),
				   $"/set : {string.Join("|", Ferramenta("/set "))}; /set hp: {string.Join("|", Ferramenta("/set hp"))}");
		AfirmarCmd("**O \"/get\" COMPLETA OS CAMPOS QUE SE LEEM**: o \"/get hp\" acha a vida", Ferramenta("/get hp").FirstOrDefault() == "/get HP ", string.Join("|", Ferramenta("/get hp")));
		AfirmarCmd("**O \"/planet\" COMPLETA OS LUGARES**: o \"/planet na\" traz Namek", string.Join("|", Ferramenta("/planet na")) == "/planet Namek ", string.Join("|", Ferramenta("/planet na")));
		AfirmarCmd("**O \"/giveitem\" COMPLETA OS ITENS**: o \"/giveitem senz\" traz o Senzu", Ferramenta("/giveitem senz").Contains("/giveitem Senzu "), string.Join("|", Ferramenta("/giveitem senz")));
		AfirmarCmd("**O \"/removeitem\" COMPLETA OS ITENS**: o \"/removeitem senz\" traz o Senzu", Ferramenta("/removeitem senz").Contains("/removeitem Senzu "), string.Join("|", Ferramenta("/removeitem senz")));
		AfirmarCmd("**O \"/npc\" COMPLETA OS MOLDES** (com a lista que o servidor mandar): o \"/npc cid\" traz o cidadao, e o \"/npc hab\" o acha pelo nome", string.Join("|", Ferramenta("/npc cid")) == "/npc cidadao "
				   && string.Join("|", Ferramenta("/npc hab")) == "/npc cidadao ", $"/npc cid: {string.Join("|", Ferramenta("/npc cid"))}; /npc hab: {string.Join("|", Ferramenta("/npc hab"))}");
		AfirmarCmd("...e o jogador opcional do fim, depois do numero opcional pulado: \"/giveitem Senzu ma\" e \"/giveitem Senzu 5 ma\" completam o JOGADOR",
				   Completa("/giveitem Senzu ma") == "/giveitem Senzu Maria|/giveitem Senzu Mario" && Completa("/giveitem Senzu 5 ma") == "/giveitem Senzu 5 Maria|/giveitem Senzu 5 Mario"
				   && Completa("/set BP 5000 ma") == "/set BP 5000 Maria|/set BP 5000 Mario", $"{Completa("/giveitem Senzu ma")}; {Completa("/set BP 5000 ma")}");

		// a dica de um valor (a zona de um jogador, o nome de um planeta): dois "Gemeo" online, um valor vazio (o nome que nao coube no fio)
		ValorDeArgumento[] gente = [new("Gemeo", "Terra"), new("Gemeo", "Namek"), new("Maria", "Namek"), new("", "Terra")];
		string ComDica(string linha) => string.Join("|", ComandosDeAdmin.Sugerir(linha, ComandosDeAdmin.Todos, _ => gente).Select(s => $"{s.Linha}={s.Detalhe}"));
		AfirmarCmd("**O VALOR REPETIDO SAI UMA VEZ**: de dois \"Gemeo\" online, o \"/tp \" e o \"/tp ge\" mostram um so, com a dica dele",
				   ComDica("/tp ").Split('|').Count(l => l.StartsWith("/tp Gemeo=", StringComparison.Ordinal)) == 1 && ComDica("/tp ge") == "/tp Gemeo=Terra",
				   $"/tp : {ComDica("/tp ")}; /tp ge: {ComDica("/tp ge")}");
		AfirmarCmd("**A DICA TAMBEM SE PROCURA**: o \"/tp nam\" acha pela zona quem esta em Namek -- e, dos dois \"Gemeo\", mostra o de la (o repetido so sai depois de casar com o digitado)",
				   ComDica("/tp nam") == "/tp Gemeo=Namek|/tp Maria=Namek", ComDica("/tp nam"));
		AfirmarCmd("...o valor VAZIO nao vira sugestao", !ComDica("/tp ").Contains("/tp =", StringComparison.Ordinal), ComDica("/tp "));
		AfirmarCmd("...e a sugestao de um valor sem dica nao explica nada (o uso do comando ja esta em cima da lista), nem carrega comando",
				   ComandosDeAdmin.Sugerir("/tp ", ComandosDeAdmin.Todos, Valores).All(s => s.Detalhe.Length == 0 && s.Comando == null)
				   && ComandosDeAdmin.Sugerir("/t", ComandosDeAdmin.Todos, Valores).All(s => s.Detalhe.Length > 0 && s.Comando != null));

		// ---------------------------------------------------------------- o texto do aviso
		string? Nome(int id) => id == 12 ? "Maria" : id == 0 ? "Admin" : null;
		string Aviso(string fio, string arg) => ComandosDeAdmin.Mostrar(fio, arg, Nome);
		AfirmarCmd("**O AVISO MOSTRA O COMANDO COMO SE DIGITA**, com o id do jogador trocado pelo NOME (o de quem ja saiu fica \"#99\"), e o texto livre inteiro, com as barras dele",
				   Aviso("admin_ir", "12") == "/tp Maria" && Aviso("admin_curar", "99") == "/heal #99" && Aviso("admin_pm", "12|oi | tudo") == "/pm Maria oi | tudo",
				   $"{Aviso("admin_ir", "12")}; {Aviso("admin_curar", "99")}; {Aviso("admin_pm", "12|oi | tudo")}");
		AfirmarCmd("...os pedacos na ORDEM EM QUE SE DIGITAM, e nao na do fio: `admin_forma [x|ssj4]` vira \"/form ssj4 x\" e `admin_marco [x|3]`, \"/milestone 3 x\"; o que se separa por espaco fica como esta",
				   Aviso("admin_forma", "x|ssj4") == "/form ssj4 x" && Aviso("admin_marco", "x|3") == "/milestone 3 x" && Aviso("admin_custos_alem", "revive 350") == "/costs revive 350",
				   $"{Aviso("admin_forma", "x|ssj4")}; {Aviso("admin_marco", "x|3")}");
		AfirmarCmd("...e o comando SEM argumento (ou usado sem nenhum) sai so com o nome: \"/save\", \"/heal\"",
				   Aviso("admin_salvar", "") == "/save" && Aviso("admin_curar", "") == "/heal" && Aviso("sdb_reset", "") == "/resetsuperballs",
				   $"{Aviso("admin_salvar", "")}; {Aviso("admin_curar", "")}");
		AfirmarCmd("...dois comandos no mesmo `cmd`: o de argumento fixo igual ao que chegou (\"/clearweather\") e, senao, o que leva argumentos (\"/weather\", mesmo com um pedaco so)",
				   Aviso("admin_clima", "Limpo") == "/clearweather" && Aviso("admin_clima", "Nevasca|1.00") == "/weather Nevasca 1.00" && Aviso("admin_clima", "Nevasca") == "/weather Nevasca"
				   && Aviso("admin_cargo_tirar", "kaioshin") == "/takerank kaioshin" && Aviso("admin_cargo_tirar_de", "x|kaioshin") == "/takerankfrom x kaioshin"
				   && Aviso("trn_agenda", "terra 1") == "/tournamentschedule terra 1");
		AfirmarCmd("...O JOGADOR-OU-CONTA do `/mute`: o id de quem esta no mundo vira o nome; o que nao e id de ninguem fica como veio (e o nome de uma conta)",
				   Aviso("admin_calar", "12") == "/mute Maria" && Aviso("admin_calar", "99") == "/mute 99" && Aviso("admin_calar", "bancada_x") == "/mute bancada_x",
				   $"{Aviso("admin_calar", "12")}; {Aviso("admin_calar", "99")}");
		AfirmarCmd("...e o pedaco vazio no meio do `arg` nao deixa buraco no texto: `admin_marco [x|]` e \"/milestone x\"",
				   Aviso("admin_marco", "x|") == "/milestone x" && Aviso("admin_forma", "|ssj4") == "/form ssj4", $"{Aviso("admin_marco", "x|")}; {Aviso("admin_forma", "|ssj4")}");
		AfirmarCmd("...e nas FERRAMENTAS DE TESTE, com o jogador por ultimo e o separador de espaco do `/pos`: `admin_por [12|BP|5000]` e \"/set BP 5000 Maria\", `admin_item_dar [0|Senzu|1]` e \"/giveitem Senzu 1 Admin\"",
				   Aviso("admin_por", "12|BP|5000") == "/set BP 5000 Maria" && Aviso("admin_item_dar", "0|Senzu|1") == "/giveitem Senzu 1 Admin" && Aviso("admin_tile", "12 34") == "/pos 12 34"
				   && Aviso("admin_npc", "cidadao|3") == "/npc cidadao 3" && Aviso("admin_deus", "") == "/god" && Aviso("admin_npc_apagar", "99") == "/delnpc #99",
				   $"{Aviso("admin_por", "12|BP|5000")}; {Aviso("admin_item_dar", "0|Senzu|1")}; {Aviso("admin_tile", "12 34")}");
		AfirmarCmd("...e o `cmd` que a tabela nao conhece sai SEM o argumento (o codigo da limpeza total nao vai pro chat dos outros admins)",
				   Aviso("admin_limpar_ja", "AB12") == "admin_limpar_ja" && Aviso("admin_do_futuro", "segredo") == "admin_do_futuro");
		AfirmarCmd("O APELIDO DE UM VERB: o nome dele so com letras e numeros, sem acento e em minusculas",
				   ComandosDeAdmin.Apelido("Torneio: Forcar Terra") == "torneioforcarterra" && ComandosDeAdmin.Apelido("Who (admin)") == "whoadmin"
				   && ComandosDeAdmin.Apelido("Céu Limpo") == "ceulimpo");
	}
}
