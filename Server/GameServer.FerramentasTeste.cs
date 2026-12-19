using System.Globalization;
using Godot;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Verbos;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DAS FERRAMENTAS DE TESTE DO ADMIN (`--ferramentasteste`) -- o dono (2026-11-26, o pedido 257): *"faca todas as opcoes
/// de debug q sao bons ao qual adms tenham pra testar tudo do jogo e editar oq quiser"*. As ferramentas moram em
/// `GameServer.AdminFerramentas.cs` (o servidor) e em `Core/Verbos/FerramentasDeAdmin.cs` (os campos da ficha, os itens, os lugares).
///
/// DUAS METADES.
///   1. O CORE, sem jogador nenhum: ler e escrever um campo da ficha pelo nome (a faixa, o inteiro, o sim/nao, o travado, o que
///      nao vai pro save), os itens que se dao e os lugares.
///   2. OS COMANDOS, com tres clientes crus entrando pela porta -- a Ana e a Bia admins, o Joca jogador comum --, cada um mandado
///      pelo `C2S.Verbo` de producao: o efeito, as recusas (com o contra-exemplo de cada uma), o que vai pro disco, o que o ALVO le
///      (nada que diga "admin") e o aviso que a outra admin le.
///
/// O QUE A BANCADA MEXE E DEVOLVE: as tres contas dela (apagadas no fim), o `admin.log`, o maior BP do servidor (`GainKnobs.TopBP`),
/// o adianto do ceu, o planeta que ela marca como destruido e os NPCs que cria.
///
///     Godot --headless --path . --server --port 13171 --ferramentasteste
/// </summary>
public partial class GameServer
{
	private int _frmOk, _frmFalhou;
	private bool _frmRodando, _frmJaRodou;

	private void AfirmarFrm(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _frmOk++; GD.Print($"[ferramentas]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _frmFalhou++; GD.PrintErr($"[ferramentas]   FALHA {nome}   [{detalhe}]"); }
	}

	private static readonly string[] ContasDaBancadaDasFerramentas = ["bancada_frm_ana", "bancada_frm_bia", "bancada_frm_joca"];

	private static string NumFrm(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

	public void RodarBancadaDasFerramentas(int porta)
	{
		if (_frmRodando || _frmJaRodou) return;
		_frmRodando = _frmJaRodou = true;
		_frmOk = _frmFalhou = 0;
		GD.Print("[ferramentas] ================ AS FERRAMENTAS DE TESTE DO ADMIN (dono, 2026-11-26, o pedido 257) ================");

		var ana = new ClienteCruDeTeste();    // admin: quem usa as ferramentas
		var bia = new ClienteCruDeTeste();    // admin: quem le o aviso
		var joca = new ClienteCruDeTeste();   // jogador comum: o alvo, que nao pode saber
		var mesa = new MesaDeClientesCrus(this, porta, ana, bia, joca);
		string contaDaAna = ContasDaBancadaDasFerramentas[0], contaDaBia = ContasDaBancadaDasFerramentas[1], contaDoJoca = ContasDaBancadaDasFerramentas[2];
		string? caminhoDoAdminLog = null;
		byte[]? adminLogDeAntes = null;
		double topBpDeAntes = GainKnobs.TopBP, adiantoDeAntes = _adiantoDoCeu;
		List<(int Quem, string Verbo, List<string> Itens)>? escolhasDeAntes = EscutaDeEscolhas;
		var daBancada = new List<ServerPlayer>();   // os NPCs que a bancada pos no mundo por conta propria
		ChaveDePlaneta? planetaMorto = null;
		int idDoFundido = 0;
		ServerPlayer? possuido = null;
		try
		{
			AsFerramentasNoCore();

			// ================================================================================================ 2. os comandos
			GD.Print("[ferramentas] -- 2) OS COMANDOS, pela porta: a Ana e a Bia admins, o Joca jogador comum --");
			if (_store == null) { AfirmarFrm("(montagem) o servidor tem onde gravar as contas", false); return; }
			ApagarContasDaBancadaDasFerramentas();
			caminhoDoAdminLog = Path.Combine(_store.Pasta, "admin.log");
			adminLogDeAntes = File.Exists(caminhoDoAdminLog) ? File.ReadAllBytes(caminhoDoAdminLog) : null;

			static int Ouviu(ClienteCruDeTeste cli, string pedaco) => cli.Falas.Count(f => f.Texto.Contains(pedaco, StringComparison.Ordinal));
			static int Avisos(ClienteCruDeTeste cli) => cli.Falas.Count(f => f.Texto.StartsWith("[admin] ", StringComparison.Ordinal) && f.Texto.Contains(" usou ", StringComparison.Ordinal));
			static bool So(List<string> ditas, string texto) => ditas.Count == 1 && ditas[0] == texto;
			static string Ditas(List<string> ditas) => ditas.Count == 0 ? "(nada)" : string.Join(" | ", ditas);
			void Verbo(ClienteCruDeTeste cli, string cmd, string arg = "")
			{
				NetDataWriter w = Protocol.Begin(Protocol.C2S.Verbo);
				w.Put(cmd);
				w.Put(arg);
				cli.Mandar(w);
			}
			// A ANA MANDA, e a bancada le o que ELA recebeu de volta (as linhas novas do chat dela, na ordem). SEM ESPERA FIXA: atras do
			// comando vai uma SENTINELA (um comando de admin que nao existe, e que por isso nao avisa ninguem), e a bancada bombeia ate a
			// resposta dela chegar -- o canal e ordenado, entao tudo o que o comando disse a Ana chegou antes. (Medido em 2026-11-26: com
			// 150 ms fixos, uma resposta em 123 chegou atrasada e caiu na conta do comando seguinte.) Depois, 40 ms pros outros clientes.
			const string Sentinela = "esse comando de administrador nao existe.";
			int mandados = 0;
			bool sentinelaChegou = true;
			List<string> Diz(string cmd, string arg = "")
			{
				int antes = ana.Falas.Count;
				mandados++;
				Verbo(ana, cmd, arg);
				Verbo(ana, "admin_eco_da_bancada");
				sentinelaChegou &= mesa.Bombeia(() => ana.Falas.Skip(antes).Any(f => f.Texto == Sentinela), 5000);
				mesa.Bombeia(() => false, 40);
				return [.. ana.Falas.Skip(antes).Select(f => f.Texto).Where(t => t != Sentinela)];
			}

			ServerPlayer? corpoDaAna = mesa.EntraNoMundo(ana, contaDaAna, "FrmAna");
			bool marcou = corpoDaAna != null && PromoverAContaDaLinhaDeComando(["--server", FlagDoAdmin, contaDaAna]);
			bool saiu = mesa.SaiDoJogo(ana, contaDaAna);
			corpoDaAna = mesa.EntraNoMundo(ana, contaDaAna, "FrmAna");
			ServerPlayer? corpoDaBia = mesa.EntraNoMundo(bia, contaDaBia, "FrmBia");
			ServerPlayer? corpoDoJoca = mesa.EntraNoMundo(joca, contaDoJoca, "FrmJoca");
			mesa.TiqueEEntrega();
			bool montou = marcou && saiu && corpoDaAna != null && corpoDaBia != null && corpoDoJoca != null && EhAdmin(corpoDaAna) && !EhAdmin(corpoDoJoca);
			if (montou)
			{
				Verbo(ana, "admin_promover", contaDaBia);
				mesa.Bombeia(() => EhAdmin(corpoDaBia!) && bia.Falas.Any(f => f.Texto.Contains(" usou /promote ", StringComparison.Ordinal)), 5000);
			}
			montou = montou && EhAdmin(corpoDaBia!);
			AfirmarFrm("(montagem) tres jogadores entraram pela porta: a Ana e a Bia com poderes de admin, o Joca comum", montou,
					   $"marcou: {marcou}; saiu e voltou: {saiu}; admin a Ana: {corpoDaAna != null && EhAdmin(corpoDaAna)}; admin a Bia: {corpoDaBia != null && EhAdmin(corpoDaBia)}");
			if (!montou) return;
			string idJ = corpoDoJoca!.Id.ToString();
			const string QuemSaiu = "nao ha ninguem no mundo com o id ou o nome '99999' (quem era pode ter saido).";
			int avisosDeAntes = Avisos(bia);
			// o maior BP do servidor bem alto: as ferramentas da ficha avisam quando o BP escrito passa dele, e isso tem regua propria
			GainKnobs.TopBP = 1e12;

			// ---------------------------------------------------------------- A. a ficha: /get, /set, /bp, /bprecord
			GD.Print("[ferramentas] -- A) a ficha: /get, /set, /bp e /bprecord --");
			List<string> d = Diz("admin_ver", "0|BP");
			AfirmarFrm("**O `/get` LE UM CAMPO DA FICHA**: `admin_ver [0|BP]` responde o BP de quem usa (o 0 e quem usa), numa linha so",
					   So(d, $"[admin] FrmAna: BP = {NumFrm(corpoDaAna!.Ficha.BP)}"), Ditas(d));
			d = Diz("admin_ver", "0|naoexiste");
			AfirmarFrm("O `/get` RECUSA o campo que a ficha nao tem", So(d, "a ficha nao tem o campo 'naoexiste'."), Ditas(d));
			d = Diz("admin_ver", "0|");
			List<string> d2 = Diz("admin_ver", ""), d3, d4;
			AfirmarFrm("...o campo vazio e a falta do campo", So(d, "diga o campo: /get <campo> [jogador].") && So(d2, "diga o campo: /get <campo> [jogador]."), $"{Ditas(d)} || {Ditas(d2)}");
			d = Diz("admin_ver", "99999|BP");
			AfirmarFrm("...e o id de quem ja saiu: uma recusa so, e nao a ficha de quem usa", So(d, QuemSaiu), Ditas(d));

			double bpAntes = corpoDoJoca.Ficha.BP;
			int falasDoJoca = joca.Falas.Count, gravadas = AccountStore.ContasGravadas;
			d = Diz("admin_por", $"{idJ}|BP|5000");
			AfirmarFrm("**O `/set` ESCREVE UM CAMPO DA FICHA**: `admin_por [Joca|BP|5000]` poe o BP de base do Joca em 5000, e a Ana le de quanto pra quanto",
					   Math.Abs(corpoDoJoca.Ficha.BP - 5000) < 1e-9 && So(d, $"[admin] FrmJoca: BP: {NumFrm(bpAntes)} -> 5000"), $"BP {corpoDoJoca.Ficha.BP:0.###}; {Ditas(d)}");
			AfirmarFrm("...E VAI PRO DISCO NA HORA: a conta do Joca foi gravada uma vez, e o personagem lido do disco tem o BP novo",
					   AccountStore.ContasGravadas == gravadas + 1 && mesa.NoDisco(contaDoJoca) is { } noDisco && Math.Abs(noDisco.Ficha.BP - 5000) < 1e-9,
					   $"gravacoes a mais: {AccountStore.ContasGravadas - gravadas}; BP no disco: {mesa.NoDisco(contaDoJoca)?.Ficha.BP:0.###}");
			AfirmarFrm("...**O ALVO NAO LE NADA**: nenhuma linha de chat chegou na conexao do Joca", joca.Falas.Count == falasDoJoca, $"linhas a mais no Joca: {joca.Falas.Count - falasDoJoca}");
			d = Diz("admin_ver", $"{idJ}|bp");
			AfirmarFrm("O `/get` LE A FICHA DE OUTRO JOGADOR pelo id, e o nome do campo nao distingue maiusculas: \"bp\" do Joca e 5000, e nao o BP de quem usa",
					   So(d, "[admin] FrmJoca: BP = 5000") && !corpoDaAna.Ficha.BP.Equals(5000d), Ditas(d));
			bool atrasada = Math.Abs(corpoDoJoca.EnvBpBase - 5000) > 1e-9;
			TickFichas();
			AfirmarFrm("(medido) ...e o cliente do alvo aprende sozinho: a ficha que o tique das fichas manda (5 Hz) ja leva o BP de base novo",
					   atrasada && Math.Abs(corpoDoJoca.EnvBpBase - 5000) < 1e-9, $"antes do tique a ficha mandada ja tinha o BP novo: {!atrasada}; depois: {corpoDoJoca.EnvBpBase:0.###}");

			// as recusas, cada uma com a linha exata e o BP como estava
			(string Arg, string Recusa, string Oque)[] recusasDoSet =
			[
				($"{idJ}|BP|0", "BP fica entre 1 e 1000000000000000000.", "fora da faixa do campo de base"),
				($"{idJ}|BP|abc", "'abc' nao e numero.", "o valor que nao e numero"),
				($"{idJ}|BP|NaN", "'NaN' nao e numero.", "o \"NaN\", que o leitor de numeros aceitaria"),
				($"{idJ}|HP|50", "o campo HP nao se escreve por aqui: ele tem porta propria (um comando ou um verb) ou nao vai pro save.", "o campo travado (a vida e a media dos membros)"),
				($"{idJ}|Zeni|50", "o campo Zeni nao se escreve por aqui: ele tem porta propria (um comando ou um verb) ou nao vai pro save.", "o zeni do bolso, que e do `/zeni`"),
				($"{idJ}|racialBp|2", "o campo racialBp nao se escreve por aqui: ele tem porta propria (um comando ou um verb) ou nao vai pro save.", "o campo que nao vai pro save"),
				($"{idJ}|naoexiste|1", "a ficha nao tem o campo 'naoexiste'.", "o campo que a ficha nao tem"),
				($"{idJ}|BP", "diga o campo e o valor: /set <campo> <valor> [jogador].", "sem o valor"),
				($"{idJ}|BP|", "diga o campo e o valor: /set <campo> <valor> [jogador].", "com o valor vazio"),
				($"{idJ}||5", "diga o campo e o valor: /set <campo> <valor> [jogador].", "com o campo vazio"),
				("99999|BP|7", QuemSaiu, "o id de quem ja saiu"),
			];
			foreach ((string arg, string recusa, string oque) in recusasDoSet)
			{
				corpoDoJoca.Ficha.BP = 5000;   // (cada recusa parte do mesmo BP: a que escrevesse nao derruba a regua da seguinte)
				double hp = corpoDoJoca.Ficha.HP, zeniDele = corpoDoJoca.Ficha.Zeni, racial = corpoDoJoca.Ficha.racialBp, bpDaAna = corpoDaAna.Ficha.BP;
				gravadas = AccountStore.ContasGravadas;
				d = Diz("admin_por", arg);
				AfirmarFrm($"O `/set` RECUSA {oque} (`admin_por [{arg}]`): a Ana le o motivo, e nada muda nem e gravado",
						   So(d, recusa) && Math.Abs(corpoDoJoca.Ficha.BP - 5000) < 1e-9 && corpoDoJoca.Ficha.HP.Equals(hp) && corpoDoJoca.Ficha.Zeni.Equals(zeniDele)
						   && corpoDoJoca.Ficha.racialBp.Equals(racial) && corpoDaAna.Ficha.BP.Equals(bpDaAna) && AccountStore.ContasGravadas == gravadas, Ditas(d));
			}
			// o fundido e quem esta em outro corpo: a ficha de agora nao e a que vai pro save
			const string NaoEADele = "FrmJoca esta fundido ou em outro corpo: a ficha de agora nao e a que vai pro save. Espere ele voltar.";
			_fundidos[corpoDoJoca.Id] = null!;
			idDoFundido = corpoDoJoca.Id;
			d = Diz("admin_por", $"{idJ}|BP|777");
			_fundidos.Remove(corpoDoJoca.Id);
			idDoFundido = 0;
			corpoDoJoca.CorpoDaPosse = new DisfarceG12();
			possuido = corpoDoJoca;
			d2 = Diz("admin_por", $"{idJ}|BP|777");
			corpoDoJoca.CorpoDaPosse = null;
			possuido = null;
			AfirmarFrm("O `/set` RECUSA QUEM ESTA FUNDIDO: a ficha de agora nao e a que vai pro save", So(d, NaoEADele), Ditas(d));
			AfirmarFrm("...E QUEM ESTA EM OUTRO CORPO (o Neo Tuffle na posse)", So(d2, NaoEADele), Ditas(d2));
			AfirmarFrm("...e o BP do Joca ficou como estava", Math.Abs(corpoDoJoca.Ficha.BP - 5000) < 1e-9, $"BP {corpoDoJoca.Ficha.BP:0.###}");
			corpoDoJoca.Ficha.BP = 5000;   // (se uma das duas recusas falhou, as reguas seguintes continuam medindo o que medem)
			double bpaddAntes = corpoDoJoca.Ficha.BPadd;
			BuffsDe(corpoDoJoca.Id)["bancada_frm"] = new BuffAtivo { Id = "bancada_frm", Nome = "Buff da bancada", Somas = { ["BPadd"] = 10 } };
			d = Diz("admin_por", $"{idJ}|bpadd|0");
			BuffsDe(corpoDoJoca.Id).Remove("bancada_frm");
			bool intacto = corpoDoJoca.Ficha.BPadd.Equals(bpaddAntes);
			d2 = Diz("admin_por", $"{idJ}|bpadd|77");
			AfirmarFrm("**O `/set` RECUSA O CAMPO QUE UM BUFF ACESO ESTA SEGURANDO** (o apagar do buff desfaria a soma em cima do valor novo): com um buff que soma ao BPadd, o `/set bpadd 0` e recusado; sem o buff, o `/set bpadd 77` entra",
					   So(d, "FrmJoca esta com um buff aceso que mexe em BPadd (Buff da bancada): o valor escrito agora sairia torto quando ele apagar. Espere apagar.") && intacto
					   && So(d2, $"[admin] FrmJoca: BPadd: {NumFrm(bpaddAntes)} -> 77") && corpoDoJoca.Ficha.BPadd.Equals(77d), $"{Ditas(d)} || {Ditas(d2)}");
			corpoDoJoca.Ficha.BPadd = bpaddAntes;
			// ...o buff que MULTIPLICA (o fator sai dividindo) e o que cobra DRENO (o `DrainMod` multiplicado, que tambem sai dividindo) seguram
			// o campo do mesmo jeito -- e o de dreno so segura o `DrainMod`. (Os nomes na caixa exata: estas reguas nao medem a caixa.)
			static string Segura(string campoCerto) =>
				$"FrmJoca esta com um buff aceso que mexe em {campoCerto} (Buff da bancada): o valor escrito agora sairia torto quando ele apagar. Espere apagar.";
			double bpmodAntes = corpoDoJoca.Ficha.BPMod, drenoAntes = corpoDoJoca.Ficha.DrainMod, techAntes = corpoDoJoca.Ficha.techskill;
			BuffsDe(corpoDoJoca.Id)["bancada_frm"] = new BuffAtivo { Id = "bancada_frm", Nome = "Buff da bancada", Fatores = { ["BPMod"] = 2 } };
			d = Diz("admin_por", $"{idJ}|BPMod|3");
			AfirmarFrm("...E O QUE UM BUFF MULTIPLICA (o fator sai dividindo): com um buff de fator no BPMod, o `/set BPMod 3` e recusado",
					   So(d, Segura("BPMod")) && corpoDoJoca.Ficha.BPMod.Equals(bpmodAntes), Ditas(d));
			corpoDoJoca.Ficha.BPMod = bpmodAntes;
			BuffsDe(corpoDoJoca.Id)["bancada_frm"] = new BuffAtivo { Id = "bancada_frm", Nome = "Buff da bancada", Dreno = 2 };
			d = Diz("admin_por", $"{idJ}|DrainMod|5");
			AfirmarFrm("...E O DRENO: com um buff que cobra dreno (o `DrainMod` multiplicado, que sai dividindo), o `/set DrainMod 5` e recusado",
					   So(d, Segura("DrainMod")) && corpoDoJoca.Ficha.DrainMod.Equals(drenoAntes), Ditas(d));
			corpoDoJoca.Ficha.DrainMod = drenoAntes;
			d = Diz("admin_por", $"{idJ}|BPadd|77");
			AfirmarFrm("(o contra-exemplo) ...e o buff de dreno so segura o DrainMod: com ele aceso, o `/set BPadd 77` entra",
					   So(d, $"[admin] FrmJoca: BPadd: {NumFrm(bpaddAntes)} -> 77") && corpoDoJoca.Ficha.BPadd.Equals(77d), Ditas(d));
			corpoDoJoca.Ficha.BPadd = bpaddAntes;
			BuffsDe(corpoDoJoca.Id)["bancada_frm"] = new BuffAtivo { Id = "bancada_frm", Nome = "Buff da bancada", Somas = { ["BPadd"] = 10 } };
			d = Diz("admin_por", $"{idJ}|DrainMod|5");
			AfirmarFrm("(o contra-exemplo) ...e o buff SEM dreno nao segura o DrainMod: com o buff que so soma ao BPadd aceso, o `/set DrainMod 5` entra",
					   So(d, $"[admin] FrmJoca: DrainMod: {NumFrm(drenoAntes)} -> 5 (este campo nao e de base: o jogo pode recalcular por cima)")
					   && corpoDoJoca.Ficha.DrainMod.Equals(5d), Ditas(d));
			corpoDoJoca.Ficha.DrainMod = drenoAntes;
			BuffsDe(corpoDoJoca.Id)["bancada_frm"] = new BuffAtivo
				{ Id = "bancada_frm", Nome = "Buff da bancada", Somas = { ["techskill"] = 1 }, Fatores = { ["techskill"] = 2 } };
			d = Diz("admin_por", $"{idJ}| techskill |9");
			BuffsDe(corpoDoJoca.Id).Remove("bancada_frm");
			AfirmarFrm("...e o nome do campo com espacos em volta nao fura a trava: \" techskill \" com um buff no techskill e recusado",
					   So(d, Segura("techskill")) && corpoDoJoca.Ficha.techskill.Equals(techAntes), Ditas(d));
			corpoDoJoca.Ficha.techskill = techAntes;
			// ...e os tres efeitos que NAO sao buff e fazem a mesma conta (somam ao ligar, tiram ao apagar): a fera, o Ki Shield e as pecas
			// de dreno. A bancada so marca o estado (a fera, o escudo, a peca): o que se mede e a recusa, e o campo como estava.
			const string SairiaTorto = ": o valor escrito agora sairia torto quando ";
			double[] daFera = [corpoDoJoca.Ficha.Tphysoff, corpoDoJoca.Ficha.Tspeed, corpoDoJoca.Ficha.Ttechnique];
			corpoDoJoca.Oozaru = Jandirus.Core.Forms.FormaOozaru.Regular;
			var entraramNaFera = new List<string>();
			foreach (string campoT in new[] { "Tphysoff", "Tspeed", "Ttechnique" })
				if (!So(Diz("admin_por", $"{idJ}|{campoT}|9"), $"FrmJoca esta na forma Oozaru, que mexe em {campoT}{SairiaTorto}ela acabar. Espere acabar.")) entraramNaFera.Add(campoT);
			bool feraIntacta = corpoDoJoca.Ficha.Tphysoff.Equals(daFera[0]) && corpoDoJoca.Ficha.Tspeed.Equals(daFera[1]) && corpoDoJoca.Ficha.Ttechnique.Equals(daFera[2]);
			corpoDoJoca.Oozaru = Jandirus.Core.Forms.FormaOozaru.Nao;
			(corpoDoJoca.Ficha.Tphysoff, corpoDoJoca.Ficha.Tspeed, corpoDoJoca.Ficha.Ttechnique) = (daFera[0], daFera[1], daFera[2]);
			AfirmarFrm("**...E O QUE A FERA SEGURA**: no Oozaru (que soma nos tres `T*` dele ao virar e tira ao voltar), o `/set` de Tphysoff, Tspeed e Ttechnique e recusado, um por um",
					   entraramNaFera.Count == 0 && feraIntacta, $"entraram: {string.Join(", ", entraramNaFera)}; intactos: {feraIntacta}");
			d = Diz("admin_por", $"{idJ}|Ttechnique|9");
			AfirmarFrm("(o contra-exemplo) ...fora da fera o Ttechnique entra",
					   d.Count == 1 && d[0].StartsWith("[admin] FrmJoca: Ttechnique: ", StringComparison.Ordinal) && corpoDoJoca.Ficha.Ttechnique.Equals(9d), Ditas(d));
			corpoDoJoca.Ficha.Ttechnique = daFera[2];
			double[] doEscudo = [corpoDoJoca.Ficha.Tphysdef, corpoDoJoca.Ficha.Tkidef];
			_escudoAtivo[corpoDoJoca.Id] = 0.5;
			var entraramNoEscudo = new List<string>();
			foreach (string campoT in new[] { "Tphysdef", "Tkidef" })
				if (!So(Diz("admin_por", $"{idJ}|{campoT}|9"), $"FrmJoca esta com o Ki Shield aceso, que mexe em {campoT}{SairiaTorto}ele apagar. Espere apagar.")) entraramNoEscudo.Add(campoT);
			bool escudoIntacto = corpoDoJoca.Ficha.Tphysdef.Equals(doEscudo[0]) && corpoDoJoca.Ficha.Tkidef.Equals(doEscudo[1]);
			_escudoAtivo.Remove(corpoDoJoca.Id);
			(corpoDoJoca.Ficha.Tphysdef, corpoDoJoca.Ficha.Tkidef) = (doEscudo[0], doEscudo[1]);
			AfirmarFrm("**...O QUE O KI SHIELD SEGURA**: com o escudo aceso (o bonus somado nos dois `T*` da defesa, tirado ao apagar), o `/set` de Tphysdef e Tkidef e recusado",
					   entraramNoEscudo.Count == 0 && escudoIntacto, $"entraram: {string.Join(", ", entraramNoEscudo)}; intactos: {escudoIntacto}");
			d = Diz("admin_por", $"{idJ}|Tkidef|9");
			AfirmarFrm("(o contra-exemplo) ...sem o escudo o Tkidef entra",
					   d.Count == 1 && d[0].StartsWith("[admin] FrmJoca: Tkidef: ", StringComparison.Ordinal) && corpoDoJoca.Ficha.Tkidef.Equals(9d), Ditas(d));
			corpoDoJoca.Ficha.Tkidef = doEscudo[1];
			double kimodAntes = corpoDoJoca.Ficha.KiMod;
			corpoDoJoca.Ficha.drenoVestido = 1;
			d = Diz("admin_por", $"{idJ}|KiMod|2");
			corpoDoJoca.Ficha.drenoVestido = 0;
			AfirmarFrm("**...E O QUE AS PECAS DE DRENO SEGURAM**: com uma peca vestida (o bonus somado no `KiMod`, tirado ao desvestir), o `/set KiMod 2` e recusado",
					   So(d, $"FrmJoca veste pecas de dreno, que mexem em KiMod{SairiaTorto}ele as tirar. Espere tirar.") && corpoDoJoca.Ficha.KiMod.Equals(kimodAntes), Ditas(d));
			corpoDoJoca.Ficha.KiMod = kimodAntes;
			d = Diz("admin_por", $"{idJ}|KiMod|2");
			AfirmarFrm("(o contra-exemplo) ...sem peca vestida o KiMod entra", So(d, $"[admin] FrmJoca: KiMod: {NumFrm(kimodAntes)} -> 2") && corpoDoJoca.Ficha.KiMod.Equals(2d), Ditas(d));
			corpoDoJoca.Ficha.KiMod = kimodAntes;

			// a idade mora tambem no corpo
			double idadeAntes = corpoDaAna.Ficha.Idade;
			d = Diz("admin_por", "0|Idade|40,7");
			AfirmarFrm("**A IDADE MORA TAMBEM NO CORPO**: `admin_por [0|Idade|40,7]` escreve 40.7 na ficha (a virgula vale) e 40 no corpo",
					   So(d, $"[admin] FrmAna: Idade: {NumFrm(idadeAntes)} -> 40.7") && Math.Abs(corpoDaAna.Ficha.Idade - 40.7) < 1e-9 && corpoDaAna.Idade == 40,
					   $"{Ditas(d)}; ficha {corpoDaAna.Ficha.Idade}; corpo {corpoDaAna.Idade}");
			AfirmarFrm("...e e a do corpo que o save le: no disco a idade e 40", mesa.NoDisco(contaDaAna)?.Idade == 40, $"disco {mesa.NoDisco(contaDaAna)?.Idade}");
			int lentasDaAna = ana.FichasLentas;
			TickCombate(Protocol.TickSeconds);
			mesa.Bombeia(() => ana.FichasLentas > lentasDaAna, 5000);
			AfirmarFrm("(medido) ...e a idade nova chega ao cliente sozinha: a ficha lenta que o tique de combate manda quando ela muda ja diz 40",
					   ana.FichasLentas == lentasDaAna + 1 && ana.UltimaFicha?.Idade == 40, $"fichas lentas a mais: {ana.FichasLentas - lentasDaAna}; idade na ultima: {ana.UltimaFicha?.Idade}");
			int pontos = corpoDaAna.Ficha.wishedpoints;
			corpoDaAna.Idade = 33;   // (o corpo com uma idade que nao e a da ficha: escrever OUTRO campo nao pode mexer nela)
			d = Diz("admin_por", "0|wishedpoints|7");
			AfirmarFrm("...E SO A IDADE: escrever outro campo nao leva a idade da ficha pro corpo (posta em 33 pela bancada, e la ela fica)", corpoDaAna.Idade == 33, $"corpo {corpoDaAna.Idade}");
			corpoDaAna.Idade = 40;
			d2 = Diz("admin_por", "0|ResurrectedCount|1.5");
			d3 = Diz("admin_por", "0|KeepsBody|sim");
			d4 = Diz("admin_por", "0|KeepsBody|talvez");
			AfirmarFrm("O CAMPO QUE NAO E DE BASE e escrito com o aviso de que o jogo pode recalcular por cima; o inteiro recusa o quebrado; o sim/nao aceita \"sim\" e recusa o resto",
					   So(d, $"[admin] FrmAna: wishedpoints: {pontos} -> 7 (este campo nao e de base: o jogo pode recalcular por cima)") && corpoDaAna.Ficha.wishedpoints == 7
					   && So(d2, "ResurrectedCount e numero inteiro (ate 2147483647).") && corpoDaAna.Ficha.ResurrectedCount == 0
					   && So(d3, "[admin] FrmAna: KeepsBody: nao -> sim") && corpoDaAna.Ficha.KeepsBody && So(d4, "KeepsBody e sim ou nao."),
					   $"{Ditas(d)} || {Ditas(d2)} || {Ditas(d3)} || {Ditas(d4)}");

			double bpDela = corpoDaAna.Ficha.BP;
			d = Diz("admin_bp", "0|123456");
			AfirmarFrm("**O `/bp` E O `/set BP`**: `admin_bp [0|123456]` poe o BP de base de quem usa em 123456",
					   So(d, $"[admin] FrmAna: BP: {NumFrm(bpDela)} -> 123456") && Math.Abs(corpoDaAna.Ficha.BP - 123456) < 1e-9, Ditas(d));
			d = Diz("admin_bp", "0");
			d2 = Diz("admin_bp", "0|");
			d3 = Diz("admin_bp", "0|x");
			AfirmarFrm("O `/bp` RECUSA a falta do valor, o valor vazio e o que nao e numero",
					   So(d, "diga o BP: /bp <valor> [jogador].") && So(d2, "diga o BP: /bp <valor> [jogador].") && So(d3, "'x' nao e numero.") && Math.Abs(corpoDaAna.Ficha.BP - 123456) < 1e-9,
					   $"{Ditas(d)} || {Ditas(d2)} || {Ditas(d3)}");

			// o maior BP do servidor
			GainKnobs.TopBP = 1000;
			d = Diz("admin_bp", $"{idJ}|9000");
			AfirmarFrm("**O BP ESCRITO ACIMA DO MAIOR DO SERVIDOR AVISA**: com o maior em 1000, por 9000 no Joca traz uma segunda linha -- o maior e a regua das escalas de ganho de todos, e so sobe",
					   d.Count == 2 && d[0] == "[admin] FrmJoca: BP: 5000 -> 9000"
					   && d[1] == "[admin] atencao: esse BP passa do maior do servidor (1000), que e a regua das escalas de ganho de todos e so sobe. Depois de baixar o BP de volta, /bprecord recalcular o refaz.",
					   Ditas(d));
			GainKnobs.TopBP = 900;
			corpoDoJoca.Ficha.BP = 9000;
			d = Diz("admin_bp", $"{idJ}|900");
			AfirmarFrm("(o contra-exemplo) ...e o BP IGUAL ao maior nao avisa (so o que passa dele): com o maior em 900, por 900 no Joca e uma linha so", So(d, "[admin] FrmJoca: BP: 9000 -> 900"), Ditas(d));
			GainKnobs.TopBP = 5e17;
			d = Diz("admin_topbp");
			AfirmarFrm("O `/bprecord` MOSTRA o maior BP do servidor (posto em 5e17 pela bancada, como se o tique o tivesse subido)",
					   So(d, "[admin] o maior BP do servidor (a regua das escalas de ganho): 500000000000000000. /bprecord recalcular o refaz pelos jogadores de agora."), Ditas(d));
			d = Diz("admin_topbp", "xyz");
			AfirmarFrm("...recusa o que nao e \"recalcular\", sem mexer nele", So(d, "uso: /bprecord, ou /bprecord recalcular.") && GainKnobs.TopBP.Equals(5e17), Ditas(d));
			// (o que se mede daqui nao depende do `/bp` nem da recusa de cima: a Ana com 123456, o maior em 5e17, e um corpo SEM DONO de 9 bilhoes ao lado)
			corpoDaAna.Ficha.BP = 123456;
			GainKnobs.TopBP = 5e17;
			ServerPlayer? forte = NascerNpc("cidadao", corpoDaAna.Zone, corpoDaAna.Pos + new Vec2(0, ZoneCollision.TileSize * 6), 7_957_102);
			if (forte != null) { daBancada.Add(forte); forte.Ficha.BP = 9e9; }
			double maior = Jogadores.Max(p => p.Ficha.BP);
			d = Diz("admin_topbp", "recalcular");
			AfirmarFrm("**...E O `/bprecord recalcular` O REFAZ**: o maior volta a ser o maior BP de base entre os JOGADORES de agora (a Ana, com 123456) -- o corpo sem dono de 9 bilhoes ao lado nao conta",
					   forte != null && So(d, $"[admin] maior BP do servidor: 500000000000000000 -> {maior:0}.") && GainKnobs.TopBP.Equals(maior) && Math.Abs(maior - 123456) < 1e-9, Ditas(d));
			GainKnobs.TopBP = 5e17;
			d = Diz("admin_topbp", "RECALCULAR");
			AfirmarFrm("...sem distinguir maiusculas: \"RECALCULAR\" tambem o refaz", So(d, $"[admin] maior BP do servidor: 500000000000000000 -> {maior:0}.") && GainKnobs.TopBP.Equals(maior), Ditas(d));
			List<(ServerPlayer Quem, double Bp)> bps = [.. Jogadores.Select(p => (p, p.Ficha.BP))];
			foreach ((ServerPlayer quem, _) in bps) quem.Ficha.BP = 0.5;
			d = Diz("admin_topbp", "recalcular");
			foreach ((ServerPlayer quem, double bp) in bps) quem.Ficha.BP = bp;
			AfirmarFrm("...e NUNCA ABAIXO DE 1, o valor com que ele nasce: com todo jogador abaixo de 1 (posto pela bancada), o maior fica em 1",
					   GainKnobs.TopBP.Equals(1d) && d.Count == 1 && d[0].EndsWith(" -> 1.", StringComparison.Ordinal), Ditas(d));
			if (forte != null && _players.ContainsKey(forte.Id)) { RemoverNpc(forte); daBancada.Remove(forte); }
			GainKnobs.TopBP = 1e12;

			// ---------------------------------------------------------------- B. o zeni
			GD.Print("[ferramentas] -- B) o zeni: /zeni --");
			double zeni = corpoDoJoca.Ficha.Zeni;
			falasDoJoca = joca.Falas.Count;
			gravadas = AccountStore.ContasGravadas;
			d = Diz("admin_zeni", $"{idJ}|500");
			AfirmarFrm("**O `/zeni` SOMA AO BOLSO**: `admin_zeni [Joca|500]` da 500 zeni ao Joca, e a Ana le de quanto pra quanto",
					   corpoDoJoca.Ficha.Zeni.Equals(zeni + 500) && So(d, $"[admin] FrmJoca: {zeni:0} -> {zeni + 500:0} zeni."), $"zeni {corpoDoJoca.Ficha.Zeni:0}; {Ditas(d)}");
			AfirmarFrm("...o zeni novo vai pro disco na hora, e o Joca nao le nada",
					   AccountStore.ContasGravadas == gravadas + 1 && mesa.NoDisco(contaDoJoca)?.Ficha.Zeni.Equals(zeni + 500) == true && joca.Falas.Count == falasDoJoca,
					   $"gravacoes a mais: {AccountStore.ContasGravadas - gravadas}; no disco: {mesa.NoDisco(contaDoJoca)?.Ficha.Zeni:0}; linhas a mais no Joca: {joca.Falas.Count - falasDoJoca}");
			bool carteiraAtrasada = !CarteiraEmDia(corpoDoJoca);
			VigiarAsCarteiras();
			AfirmarFrm("(medido) ...e a carteira chega ao cliente dele sozinha: a vigia das carteiras (a cada tique) manda o que o cliente ainda nao viu",
					   carteiraAtrasada && CarteiraEmDia(corpoDoJoca), $"antes da vigia a carteira ja estava em dia: {!carteiraAtrasada}");
			d = Diz("admin_zeni", $"{idJ}|-200");
			AfirmarFrm("O NUMERO NEGATIVO TIRA: -200 deixa o Joca com 300 a mais do que tinha", corpoDoJoca.Ficha.Zeni.Equals(zeni + 300) && So(d, $"[admin] FrmJoca: {zeni + 500:0} -> {zeni + 300:0} zeni."), Ditas(d));
			d = Diz("admin_zeni", $"{idJ}|10,9");
			d2 = Diz("admin_zeni", $"{idJ}|-10,9");
			AfirmarFrm("A PARTE QUEBRADA NAO CONTA, pra mais e pra menos (e a virgula vale): 10,9 da 10, e -10,9 tira 10",
					   corpoDoJoca.Ficha.Zeni.Equals(zeni + 300) && So(d, $"[admin] FrmJoca: {zeni + 300:0} -> {zeni + 310:0} zeni.") && So(d2, $"[admin] FrmJoca: {zeni + 310:0} -> {zeni + 300:0} zeni."),
					   $"{Ditas(d)} || {Ditas(d2)}");
			d = Diz("admin_zeni", $"{idJ}|-999999999");
			AfirmarFrm("**O BOLSO NAO FICA ABAIXO DE ZERO**: tirar mais do que ha deixa em 0", corpoDoJoca.Ficha.Zeni.Equals(0d) && So(d, $"[admin] FrmJoca: {zeni + 300:0} -> 0 zeni."), Ditas(d));
			corpoDoJoca.Ficha.Zeni = 0;
			d = Diz("admin_zeni", $"{idJ}|1e300");
			AfirmarFrm("**...NEM PASSA DO TETO**: 1e300 de uma vez deixa no teto (1e15) -- o zeni nunca vira infinito",
					   corpoDoJoca.Ficha.Zeni.Equals(MaxDeZeniDoAdmin) && So(d, "[admin] FrmJoca: 0 -> 1000000000000000 zeni."), Ditas(d));
			corpoDoJoca.Ficha.Zeni = MaxDeZeniDoAdmin;
			Diz("admin_zeni", $"{idJ}|-1e300");
			corpoDoJoca.Ficha.Zeni = 0;
			const string DigaQuanto = "diga quanto: /zeni <quanto> [jogador] (numero negativo tira).";
			foreach ((string arg, string recusa, string oque) in new[]
			{
				($"{idJ}|abc", DigaQuanto, "o que nao e numero"), (idJ, DigaQuanto, "a falta do numero"), ($"{idJ}|NaN", DigaQuanto, "o \"NaN\", que o leitor de numeros aceitaria"),
				("99999|5", QuemSaiu, "o id de quem ja saiu"),
			})
			{
				corpoDoJoca.Ficha.Zeni = 0;
				double daAna = corpoDaAna.Ficha.Zeni;
				d = Diz("admin_zeni", arg);
				AfirmarFrm($"O `/zeni` RECUSA {oque} (`admin_zeni [{arg}]`), e nenhum bolso muda", So(d, recusa) && corpoDoJoca.Ficha.Zeni.Equals(0d) && corpoDaAna.Ficha.Zeni.Equals(daAna), Ditas(d));
			}
			corpoDoJoca.Ficha.Zeni = 0;
			double zeniDaAna = corpoDaAna.Ficha.Zeni;
			d = Diz("admin_zeni", "0|50");
			AfirmarFrm("...e sem jogador (o 0) e em quem usa", corpoDaAna.Ficha.Zeni.Equals(zeniDaAna + 50) && So(d, $"[admin] FrmAna: {zeniDaAna:0} -> {zeniDaAna + 50:0} zeni."), Ditas(d));

			// ---------------------------------------------------------------- C. os itens
			GD.Print("[ferramentas] -- C) a mochila: /giveitem e /removeitem --");
			ItemDef? senzu = ItensDoAdmin.Achar("Senzu");
			ItemDef? solto = ItensDoAdmin.Todos.FirstOrDefault(i => !i.Empilhavel);
			if (senzu == null || solto == null || !senzu.Empilhavel) AfirmarFrm("(montagem) o catalogo tem o Senzu (empilhavel) e um item que nao empilha", false, $"senzu: {senzu?.Id}; solto: {solto?.Id}");
			else
			{
				int tinha = corpoDoJoca.Mochila.Quantos("Senzu");
				string sig = corpoDoJoca.SigMochila;
				falasDoJoca = joca.Falas.Count;
				gravadas = AccountStore.ContasGravadas;
				d = Diz("admin_item_dar", $"{idJ}|senzu|3");
				AfirmarFrm("**O `/giveitem` POE O ITEM NA MOCHILA**: `admin_item_dar [Joca|senzu|3]` da tres Senzu ao Joca (o id nao distingue maiusculas), e a Ana le o que ele recebeu",
						   corpoDoJoca.Mochila.Quantos("Senzu") == tinha + 3 && So(d, $"[admin] FrmJoca recebeu 3x {senzu.Nome}."), $"Senzu: {tinha} -> {corpoDoJoca.Mochila.Quantos("Senzu")}; {Ditas(d)}");
				AfirmarFrm("...a mochila com o item novo vai pro cliente dele NA HORA (a assinatura do que foi mandado mudou), e ele nao le nada",
						   corpoDoJoca.SigMochila != sig && joca.Falas.Count == falasDoJoca, $"assinatura mudou: {corpoDoJoca.SigMochila != sig}; linhas a mais no Joca: {joca.Falas.Count - falasDoJoca}");
				AfirmarFrm("...e o item dado vai pro disco na hora", AccountStore.ContasGravadas == gravadas + 1 && mesa.NoDisco(contaDoJoca)?.Mochila.Quantos("Senzu") == tinha + 3,
						   $"gravacoes a mais: {AccountStore.ContasGravadas - gravadas}; no disco: {mesa.NoDisco(contaDoJoca)?.Mochila.Quantos("Senzu")}");
				d = Diz("admin_item_dar", $"{idJ}|Senzu");
				d2 = Diz("admin_item_dar", $"{idJ}|Senzu|");
				AfirmarFrm("SEM A QUANTIDADE E UM: `admin_item_dar [Joca|Senzu]` e `[Joca|Senzu|]` dao um cada",
						   corpoDoJoca.Mochila.Quantos("Senzu") == tinha + 5 && So(d, $"[admin] FrmJoca recebeu 1x {senzu.Nome}.") && So(d2, $"[admin] FrmJoca recebeu 1x {senzu.Nome}."),
						   $"{Ditas(d)} || {Ditas(d2)}");
				d = Diz("admin_item_dar", $"{idJ}|Senzu|5000");
				AfirmarFrm($"O TETO DE UMA VEZ: pedir 5000 da {MaxDeItensPorComando}", corpoDoJoca.Mochila.Quantos("Senzu") == tinha + 5 + MaxDeItensPorComando
						   && So(d, $"[admin] FrmJoca recebeu {MaxDeItensPorComando}x {senzu.Nome}."), Ditas(d));
				int agora = corpoDoJoca.Mochila.Quantos("Senzu");
				const string QuantidadeRuim = "a quantidade e um numero inteiro, de 1 pra cima.";
				string aposentado = ItensAposentados.Todos.First(a => a.Id != "Staff").Id;
				(string Arg, string Recusa, string Oque)[] recusasDoItem =
				[
					($"{idJ}|naoexiste|1", "nao ha item 'naoexiste' pra dar: vale o id de um item do catalogo (as Esferas do Dragao e os itens aposentados nao se dao por aqui).", "o item que nao existe"),
					($"{idJ}|{aposentado}|1", $"nao ha item '{aposentado}' pra dar: vale o id de um item do catalogo (as Esferas do Dragao e os itens aposentados nao se dao por aqui).", "o item aposentado"),
					($"{idJ}|Senzu|0", QuantidadeRuim, "a quantidade zero"),
					($"{idJ}|Senzu|-2", QuantidadeRuim, "a quantidade negativa"),
					($"{idJ}|Senzu|1.5", QuantidadeRuim, "a quantidade quebrada"),
					($"{idJ}|Senzu|x", QuantidadeRuim, "a quantidade que nao e numero"),
					(idJ, "diga o item: /giveitem <item> [quantos] [jogador].", "a falta do item"),
					($"{idJ}|", "diga o item: /giveitem <item> [quantos] [jogador].", "o item vazio"),
					("99999|Senzu|1", QuemSaiu, "o id de quem ja saiu"),
				];
				foreach ((string arg, string recusa, string oque) in recusasDoItem)
				{
					sig = corpoDoJoca.SigMochila;
					int daAna = corpoDaAna.Mochila.Ocupados, ocupados = corpoDoJoca.Mochila.Ocupados;
					d = Diz("admin_item_dar", arg);
					AfirmarFrm($"O `/giveitem` RECUSA {oque} (`admin_item_dar [{arg}]`): a Ana le o motivo e nenhuma mochila muda",
							   So(d, recusa) && corpoDoJoca.Mochila.Quantos("Senzu") == agora && corpoDoJoca.Mochila.Ocupados == ocupados && corpoDaAna.Mochila.Ocupados == daAna
							   && corpoDoJoca.SigMochila == sig, Ditas(d));
				}
				int cabem = Inventario.Slots - corpoDoJoca.Mochila.Ocupados;
				d = Diz("admin_item_dar", $"{idJ}|{solto.Id}|40");
				AfirmarFrm($"**O QUE NAO CABE NAO SOME CALADO**: 40 de um item que nao empilha ({solto.Id}) numa mochila com {cabem} espacos livres -- entram {cabem}, e a Ana le quantos nao couberam",
						   cabem is > 0 and < 40 && corpoDoJoca.Mochila.Quantos(solto.Id) == cabem && corpoDoJoca.Mochila.Ocupados == Inventario.Slots
						   && So(d, $"[admin] FrmJoca recebeu {cabem}x {solto.Nome}; {40 - cabem} nao coube(ram) na mochila ({Inventario.Slots} espacos)."), Ditas(d));

				// (o que se mede no `/removeitem` nao depende de o `/giveitem` ter dado: a bancada acerta a mochila do Joca por conta propria)
				corpoDoJoca.Mochila.Tirar("Senzu", int.MaxValue);
				corpoDoJoca.Mochila.Guardar("Senzu", MaxDeItensPorComando + 5);
				agora = corpoDoJoca.Mochila.Quantos("Senzu");
				int soltos = corpoDoJoca.Mochila.Quantos(solto.Id);
				MandarMochila(corpoDoJoca);
				sig = corpoDoJoca.SigMochila;
				gravadas = AccountStore.ContasGravadas;
				falasDoJoca = joca.Falas.Count;
				d = Diz("admin_item_tirar", $"{idJ}|senzu|2");
				AfirmarFrm("**O `/removeitem` TIRA DA MOCHILA**: `admin_item_tirar [Joca|senzu|2]` tira dois Senzu, e a Ana le o que ele perdeu",
						   corpoDoJoca.Mochila.Quantos("Senzu") == agora - 2 && So(d, $"[admin] FrmJoca perdeu 2x {senzu.Nome}."), Ditas(d));
				AfirmarFrm("...a mochila sem o item tirado vai pro cliente dele na hora, e ele nao le nada",
						   corpoDoJoca.SigMochila != sig && joca.Falas.Count == falasDoJoca, $"assinatura mudou: {corpoDoJoca.SigMochila != sig}; linhas a mais no Joca: {joca.Falas.Count - falasDoJoca}");
				AfirmarFrm("...e o item tirado sai do disco na hora", AccountStore.ContasGravadas == gravadas + 1 && mesa.NoDisco(contaDoJoca)?.Mochila.Quantos("Senzu") == agora - 2,
						   $"gravacoes a mais: {AccountStore.ContasGravadas - gravadas}; no disco: {mesa.NoDisco(contaDoJoca)?.Mochila.Quantos("Senzu")}");
				int antesDoPar = corpoDoJoca.Mochila.Quantos("Senzu");
				d = Diz("admin_item_tirar", $"{idJ}| Senzu |1");
				AfirmarFrm("...e o id com espacos em volta e o mesmo item: \" Senzu \" tira um Senzu",
						   corpoDoJoca.Mochila.Quantos("Senzu") == antesDoPar - 1 && So(d, $"[admin] FrmJoca perdeu 1x {senzu.Nome}."), Ditas(d));
				int antesDoTetoDeTirar = corpoDoJoca.Mochila.Quantos("Senzu");
				d = Diz("admin_item_tirar", $"{idJ}|Senzu|5000");
				int resto = corpoDoJoca.Mochila.Quantos("Senzu");
				AfirmarFrm($"...com o mesmo teto de uma vez: pedir 5000 tira {MaxDeItensPorComando}", resto == antesDoTetoDeTirar - MaxDeItensPorComando && So(d, $"[admin] FrmJoca perdeu {MaxDeItensPorComando}x {senzu.Nome}."), Ditas(d));
				d = Diz("admin_item_tirar", $"{idJ}|Senzu|5000");
				AfirmarFrm("...e so o que ha: pedir 5000 do que sobrou tira o que sobrou", resto > 0 && corpoDoJoca.Mochila.Quantos("Senzu") == 0 && So(d, $"[admin] FrmJoca perdeu {resto}x {senzu.Nome}."), Ditas(d));
				sig = corpoDoJoca.SigMochila;
				gravadas = AccountStore.ContasGravadas;
				d = Diz("admin_item_tirar", $"{idJ}|senzu");
				AfirmarFrm("...o que nao esta na mochila nao muda nem grava nada", So(d, "FrmJoca nao tem 'senzu' na mochila.") && corpoDoJoca.SigMochila == sig && AccountStore.ContasGravadas == gravadas, Ditas(d));
				d = Diz("admin_item_tirar", idJ);
				d2 = Diz("admin_item_tirar", $"{idJ}|");
				AfirmarFrm("O `/removeitem` RECUSA a falta do item e o item vazio", So(d, "diga o item: /removeitem <item> [quantos] [jogador].") && So(d2, "diga o item: /removeitem <item> [quantos] [jogador]."),
						   $"{Ditas(d)} || {Ditas(d2)}");
				d = Diz("admin_item_tirar", $"{idJ}|{solto.Id}|0");
				AfirmarFrm("...a quantidade zero do `/removeitem`", So(d, QuantidadeRuim) && corpoDoJoca.Mochila.Quantos(solto.Id) == soltos, Ditas(d));
				d = Diz("admin_item_tirar", $"99999|{solto.Id}");
				AfirmarFrm("...e o id de quem ja saiu no `/removeitem`", So(d, QuemSaiu) && corpoDoJoca.Mochila.Quantos(solto.Id) == soltos && corpoDaAna.Mochila.Quantos(solto.Id) == 0, Ditas(d));
				// o item EM USO nao sai: o scouter ligado no rosto, com um gemeo na mochila
				ItemDef? scouter = CatalogoDeItens.Get(CatalogoDeItens.Scouter);
				corpoDoJoca.Mochila.Tirar(solto.Id, int.MaxValue);   // (a mochila estava cheia do item que nao empilha: abre espaco, seja ele qual for)
				corpoDoJoca.Mochila.Tirar(CatalogoDeItens.Scouter, int.MaxValue);
				bool couberamOsDois = corpoDoJoca.Mochila.Guardar(CatalogoDeItens.Scouter, 2) == 0;
				var poderesDeAntes = corpoDoJoca.PoderesConcedidos;
				corpoDoJoca.PoderesConcedidos |= Protocol.Poder.Scouter;
				d = Diz("admin_item_tirar", $"{idJ}|Scouter|5");
				int ficou = corpoDoJoca.Mochila.Quantos(CatalogoDeItens.Scouter);
				d2 = Diz("admin_item_tirar", $"{idJ}|Scouter");
				bool continua = corpoDoJoca.Mochila.Quantos(CatalogoDeItens.Scouter) == 1;
				corpoDoJoca.PoderesConcedidos = poderesDeAntes;
				d3 = Diz("admin_item_tirar", $"{idJ}|Scouter");
				AfirmarFrm("**O ITEM EM USO NAO SAI**: com o scouter ligado e dois na mochila, pedir cinco tira um so (o gemeo); o que esta no rosto fica, e a Ana le por que -- desligado, ele sai",
						   scouter != null && couberamOsDois && ficou == 1 && So(d, $"[admin] FrmJoca perdeu 1x {scouter.Nome}.") && continua
						   && So(d2, "FrmJoca esta usando 'Scouter' (ligado ou vestido): ele tem de tirar antes.") && corpoDoJoca.Mochila.Quantos(CatalogoDeItens.Scouter) == 0
						   && So(d3, $"[admin] FrmJoca perdeu 1x {scouter.Nome}."), $"{Ditas(d)} || {Ditas(d2)} || {Ditas(d3)}");
				// ...e o PESO VESTIDO (a conta do saque: so o vestido, e so com o corpo carregando peso)
				const string Pesos = CatalogoDeItens.Pesos;
				corpoDoJoca.Mochila.Tirar(Pesos, int.MaxValue);
				bool coubeOPeso = corpoDoJoca.Mochila.Guardar(Pesos, 1) == 0;
				string vestidoDeAntes = corpoDoJoca.Ficha.pesoVestido;
				double cargaDeAntes = corpoDoJoca.Ficha.Weighted;
				corpoDoJoca.Ficha.pesoVestido = Pesos;
				corpoDoJoca.Ficha.Weighted = 1;
				d = Diz("admin_item_tirar", $"{idJ}|{Pesos}");
				bool oVestidoFica = corpoDoJoca.Mochila.Quantos(Pesos) == 1;
				corpoDoJoca.Ficha.Weighted = 0;
				d2 = Diz("admin_item_tirar", $"{idJ}|{Pesos}");
				corpoDoJoca.Ficha.pesoVestido = vestidoDeAntes;
				corpoDoJoca.Ficha.Weighted = cargaDeAntes;
				AfirmarFrm("...NEM O PESO VESTIDO: com o peso no corpo o `/removeitem` e recusado e ele fica na mochila; com o corpo sem carga (o id ainda na ficha), ele sai",
						   coubeOPeso && oVestidoFica && So(d, $"FrmJoca esta usando '{Pesos}' (ligado ou vestido): ele tem de tirar antes.")
						   && corpoDoJoca.Mochila.Quantos(Pesos) == 0 && d2.Count == 1 && d2[0].StartsWith("[admin] FrmJoca perdeu 1x ", StringComparison.Ordinal),
						   $"coube na mochila: {coubeOPeso}; {Ditas(d)} || {Ditas(d2)}");
				// o item de ID COM ESTADO (o '|' dentro do id): o fio leva o id inteiro -- a quantidade e o que vem depois do ULTIMO '|'
				string livroDado = LivroDeEnsinamentos.Prefixo + "Kamehameha|1";
				ItemDef? oLivro = CatalogoDeItens.Get(livroDado);
				corpoDoJoca.Mochila.Tirar(livroDado, int.MaxValue);
				d = Diz("admin_item_dar", $"{idJ}|{livroDado}|1");
				AfirmarFrm("**O ITEM DE ID COM ESTADO SE DA PELO ID INTEIRO** (o `|` e parte do id: um livro de ensinamentos): `admin_item_dar [Joca|<livro>|1]` poe o livro na mochila",
						   oLivro != null && livroDado.Contains('|') && corpoDoJoca.Mochila.Quantos(livroDado) == 1 && So(d, $"[admin] FrmJoca recebeu 1x {oLivro.Nome}."),
						   $"id: {livroDado}; {Ditas(d)}");
				corpoDoJoca.Mochila.Tirar(livroDado, int.MaxValue);
				bool coubeOLivro = corpoDoJoca.Mochila.Guardar(livroDado, 1) == 0;
				d = Diz("admin_item_tirar", $"{idJ}|{livroDado}|1");
				AfirmarFrm("...E SE TIRA PELO ID INTEIRO: `admin_item_tirar [Joca|<livro>|1]` tira o livro",
						   oLivro != null && coubeOLivro && corpoDoJoca.Mochila.Quantos(livroDado) == 0 && So(d, $"[admin] FrmJoca perdeu 1x {oLivro.Nome}."),
						   $"coube na mochila: {coubeOLivro}; {Ditas(d)}");
				// o item que o catalogo NAO conhece mais (o aposentado que ficou numa mochila antiga): e a porta de saida do item estranho
				corpoDoJoca.Mochila.Pilhas.Add(new Pilha(aposentado, 1));
				d = Diz("admin_item_tirar", $"{idJ}|{aposentado}|1");
				AfirmarFrm("**O ITEM QUE O CATALOGO NAO CONHECE SAI PELO ID CRU**: um aposentado posto na mochila pela bancada sai, e a Ana le o id no lugar do nome",
						   CatalogoDeItens.Get(aposentado) == null && corpoDoJoca.Mochila.Quantos(aposentado) == 0 && So(d, $"[admin] FrmJoca perdeu 1x {aposentado}."), Ditas(d));
			}

			// ---------------------------------------------------------------- G. a hora do ceu
			GD.Print("[ferramentas] -- G) a hora do ceu: /settime --");
			RelogioDoPlaneta relogio = RelogioDoLugar(corpoDaAna);
			// (o ceu ao MEIO-DIA local antes de comecar: o adianto de cada hora pedida fica conhecido, e nao depende de que horas sao la fora)
			double diaDeAgora = relogio.DiaLocal(TempoDoMundo);
			_adiantoDoCeu += ((0.5 - (diaDeAgora - Math.Floor(diaDeAgora)) + 1) % 1) * relogio.SegundosPorDia;
			foreach ((string texto, double hora) in new[] { ("18", 18d), ("6", 6d), ("7,5", 7.5), ("24", 24d) })
			{
				double adianto = _adiantoDoCeu, pedida = hora % 24 / 24, diaAntes = relogio.DiaLocal(TempoDoMundo);
				double falta = (pedida - (diaAntes - Math.Floor(diaAntes)) + 1) % 1 * relogio.SegundosPorDia;
				d = Diz("admin_hora", texto);
				double dia = relogio.DiaLocal(TempoDoMundo), fracao = dia - Math.Floor(dia);
				double longe = Math.Min(Math.Abs(fracao - pedida), 1 - Math.Abs(fracao - pedida));
				AfirmarFrm($"**O `/settime` ADIANTA O CEU ATE A HORA DADA** (`admin_hora [{texto}]`): o relogio deste planeta marca {hora:0.#}h, e o mundo so andou PRA FRENTE, no maximo um dia",
						   longe < 0.01 && _adiantoDoCeu > adianto && Math.Abs(_adiantoDoCeu - adianto - falta) < 5 && d.Count == 1
						   && d[0].StartsWith($"[admin] ceu adiantado pras {hora:0.#}h deste planeta: ", StringComparison.Ordinal)
						   && d[0].EndsWith("O relogio do mundo andou junto, ate um dia pra frente.", StringComparison.Ordinal),
						   $"hora local {fracao * 24:0.00}; adianto +{_adiantoDoCeu - adianto:0} s de {relogio.SegundosPorDia:0}; {Ditas(d)}");
			}
			foreach (string ruim in new[] { "25", "-1", "abc", "", "NaN" })
			{
				double adianto = _adiantoDoCeu;
				d = Diz("admin_hora", ruim);
				AfirmarFrm($"O `/settime` RECUSA a hora que nao vai de 0 a 24 (`admin_hora [{ruim}]`), e o ceu nao anda", So(d, "diga a hora, de 0 a 24: /settime 18.") && _adiantoDoCeu.Equals(adianto), Ditas(d));
				_adiantoDoCeu = adianto;
			}

			// ---------------------------------------------------------------- E. o modo deus
			GD.Print("[ferramentas] -- E) o modo deus: /god --");
			// fora da zona segura do ponto de chegada (la o golpe de outro corpo ja nao pega) e sem carencia: o corpo do Joca apanha
			corpoDoJoca.Pos += new Vec2(ZoneCollision.TileSize * 40, 0);
			corpoDoJoca.Combate.Carencia = 0;
			Jandirus.Core.Combat.CombatState c = corpoDoJoca.Combate;
			Jandirus.Core.Combat.BodyPart membro = c.Corpo.Partes[0];
			AfirmarFrm("(montagem) fora do modo deus o corpo do Joca pode ser atingido: nem blindado, nem intocavel", !c.Blindado && !c.Intocavel && !corpoDoJoca.ModoDeus,
					   $"blindado {c.Blindado}; intocavel {c.Intocavel}");
			falasDoJoca = joca.Falas.Count;
			d = Diz("admin_deus", idJ);
			AfirmarFrm("**O `/god` LIGA O MODO DEUS**: `admin_deus [Joca]` -- a Ana le o que ele faz, e o Joca nao le nada",
					   corpoDoJoca.ModoDeus && joca.Falas.Count == falasDoJoca
					   && So(d, "[admin] FrmJoca esta no modo deus: nada o fere, ele nao cai e nao morre das mortes comuns (as de regra continuam: o /kill, um desejo, a velhice, o preco de uma tecnica), e o Ki e o vigor nao acabam. "
								+ "Nao vai pro save: sai com o relog, ou com /god de novo."), Ditas(d));
			double vida = c.Corpo.Vida();
			bool feriuOGolpe = c.Ferir(membro, 30, letal: true), feriuOMundo = c.Ferir(membro, 30, letal: true, doMundo: true);
			AfirmarFrm("**NO MODO DEUS NADA FERE**: o golpe de outro corpo e o dano do mundo (o `Ferir` com e sem `doMundo`) nao pegam, e a vida fica como estava",
					   !feriuOGolpe && !feriuOMundo && c.Corpo.Vida().Equals(vida) && c.Blindado && c.IntocavelPara(corpoDaAna.Combate),
					   $"o golpe pegou: {feriuOGolpe}; o mundo pegou: {feriuOMundo}; vida {vida:0.###} -> {c.Corpo.Vida():0.###}");
			double antesDaTopada = c.Corpo.Vida();
			Espalhar(corpoDoJoca, 40, letal: true);
			AfirmarFrm("...NEM A FOME NEM A TOPADA (o `Espalhar`, que escreve a vida dos membros direto)", c.Corpo.Vida().Equals(antesDaTopada), $"vida {antesDaTopada:0.###} -> {c.Corpo.Vida():0.###}");
			c.Nocautear(5);
			AfirmarFrm("...ELE NAO CAI (o `Nocautear`)", !corpoDoJoca.Ficha.KO);
			bool morreu = c.Morrer();
			AfirmarFrm("...E NAO MORRE pela morte que passa pelo seguro (o `Morrer` devolve falso)", !morreu && !corpoDoJoca.Ficha.dead);
			// (se a morte, o nocaute ou um golpe pegaram -- o modo deus com defeito --, o corpo volta inteiro: o que vem depois continua medindo o que mede)
			if (corpoDoJoca.Ficha.dead || corpoDoJoca.Ficha.KO || !c.Corpo.Vida().Equals(vida)) { Restaurar(corpoDoJoca, reviver: true); c.Carencia = 0; }
			corpoDoJoca.Ficha.Ki = 0;
			corpoDoJoca.Ficha.stamina = 0;
			TickDosRelogiosDoCorpo(Protocol.TickSeconds);
			bool kiCheio = corpoDoJoca.Ficha.Ki.Equals(corpoDoJoca.Ficha.MaxKi), vigorCheio = corpoDoJoca.Ficha.stamina.Equals(corpoDoJoca.Ficha.maxstamina);
			string cheios = $"Ki {corpoDoJoca.Ficha.Ki:0.###} de {corpoDoJoca.Ficha.MaxKi:0.###}; vigor {corpoDoJoca.Ficha.stamina:0.###} de {corpoDoJoca.Ficha.maxstamina:0.###}";
			corpoDoJoca.Ficha.Ki = corpoDoJoca.Ficha.MaxKi * 1.3;
			TickDosRelogiosDoCorpo(Protocol.TickSeconds);
			double sobraNoModoDeus = corpoDoJoca.Ficha.Ki / corpoDoJoca.Ficha.MaxKi;
			AfirmarFrm("**...E O KI NAO ACABA**: zerado, volta cheio no tique dos relogios do corpo", kiCheio, cheios);
			AfirmarFrm("...NEM O VIGOR: zerado, volta cheio no mesmo tique", vigorCheio, cheios);

			// quem esta em outro corpo nao LIGA (e desliga, se ja estava). Cada regua parte do estado que a bancada poe.
			const string Espera = "FrmJoca esta fundido ou em outro corpo: o modo deus espera ele voltar.";
			corpoDoJoca.CorpoDaPosse = new DisfarceG12();
			possuido = corpoDoJoca;
			corpoDoJoca.ModoDeus = true;
			d = Diz("admin_deus", idJ);
			AfirmarFrm("**O `/god` DESLIGA EM QUALQUER ESTADO**: ligado no Joca, que agora esta em outro corpo (posto pela bancada), o comando o desliga",
					   !corpoDoJoca.ModoDeus && So(d, "[admin] FrmJoca saiu do modo deus."), Ditas(d));
			corpoDoJoca.ModoDeus = false;
			d = Diz("admin_deus", idJ);
			AfirmarFrm("**...E NAO LIGA EM QUEM ESTA EM OUTRO CORPO** (o estado de combate de agora nao e o dele)", !corpoDoJoca.ModoDeus && So(d, Espera), Ditas(d));
			corpoDoJoca.CorpoDaPosse = null;
			possuido = null;
			corpoDoJoca.ModoDeus = false;
			_fundidos[corpoDoJoca.Id] = null!;
			idDoFundido = corpoDoJoca.Id;
			d = Diz("admin_deus", idJ);
			_fundidos.Remove(corpoDoJoca.Id);
			idDoFundido = 0;
			AfirmarFrm("**...NEM EM QUEM ESTA FUNDIDO**", !corpoDoJoca.ModoDeus && So(d, Espera), Ditas(d));
			corpoDoJoca.ModoDeus = false;

			// (o contra-exemplo) fora do modo deus, os mesmos gestos pegam
			bool pegou = c.Ferir(membro, 5, letal: false, doMundo: true);
			double depoisDoMundo = c.Corpo.Vida();
			Espalhar(corpoDoJoca, 5, letal: false);
			double depoisDaTopada = c.Corpo.Vida();
			corpoDoJoca.Ficha.Ki = 0;
			TickDosRelogiosDoCorpo(Protocol.TickSeconds);
			bool kiNaoEncheu = corpoDoJoca.Ficha.Ki < corpoDoJoca.Ficha.MaxKi;
			corpoDoJoca.Ficha.Ki = corpoDoJoca.Ficha.MaxKi * 1.3;
			TickDosRelogiosDoCorpo(Protocol.TickSeconds);
			double sobraFora = corpoDoJoca.Ficha.Ki / corpoDoJoca.Ficha.MaxKi;
			c.Nocautear(1);
			bool caiu = corpoDoJoca.Ficha.KO;
			AfirmarFrm("(o contra-exemplo) FORA DO MODO DEUS os mesmos gestos pegam: o dano do mundo e a topada baixam a vida, e o corpo cai",
					   pegou && depoisDoMundo < vida && depoisDaTopada < depoisDoMundo && caiu,
					   $"o mundo pegou: {pegou}; vida {vida:0.###} -> {depoisDoMundo:0.###} -> {depoisDaTopada:0.###}; caiu: {caiu}");
			AfirmarFrm("(o contra-exemplo) ...e fora do modo deus o Ki zerado NAO volta cheio num tique", kiNaoEncheu, $"Ki {corpoDoJoca.Ficha.Ki:0.###} de {corpoDoJoca.Ficha.MaxKi:0.###}");
			AfirmarFrm("**O MODO DEUS NAO CORTA O KI ACIMA DO TETO** (a sobrecarga): 1,3x o teto fica, depois de um tique, como o jogo o deixa fora do modo deus -- acima do teto",
					   sobraNoModoDeus.Equals(sobraFora) && sobraFora > 1, $"no modo deus {sobraNoModoDeus:0.######}x o teto; fora {sobraFora:0.######}x");
			Restaurar(corpoDoJoca);
			d = Diz("admin_deus", "");
			bool ligouNaAna = corpoDaAna.ModoDeus;
			d2 = Diz("admin_deus", "0");
			AfirmarFrm("SEM JOGADOR (vazio ou 0) O MODO DEUS E DE QUEM USA: liga e desliga na Ana",
					   ligouNaAna && d.Count == 1 && d[0].StartsWith("[admin] FrmAna esta no modo deus:", StringComparison.Ordinal) && So(d2, "[admin] FrmAna saiu do modo deus.") && !corpoDaAna.ModoDeus,
					   $"{Ditas(d)} || {Ditas(d2)}");
			corpoDaAna.ModoDeus = false;
			d = Diz("admin_deus", "99999");
			AfirmarFrm("...e o id de quem ja saiu nao liga o modo deus em ninguem, nem em quem usa", So(d, QuemSaiu) && !Jogadores.Any(p => p.ModoDeus), Ditas(d));
			corpoDaAna.ModoDeus = false;

			// quem JA ESTAVA caido: o modo deus liga, nao levanta, e a Ana le isso numa segunda linha (que so sai pra quem esta caido)
			corpoDoJoca.ModoDeus = false;
			corpoDoJoca.Ficha.KO = true;
			d = Diz("admin_deus", idJ);
			bool ligouNoCaido = corpoDoJoca.ModoDeus && corpoDoJoca.Ficha.KO;
			corpoDoJoca.Ficha.KO = false;
			d2 = Diz("admin_deus", idJ);
			AfirmarFrm("**O MODO DEUS NAO LEVANTA QUEM JA ESTAVA CAIDO**, e a Ana le isso numa segunda linha",
					   ligouNoCaido && d.Count == 2 && d[0].StartsWith("[admin] FrmJoca esta no modo deus:", StringComparison.Ordinal)
					   && d[1] == "[admin] FrmJoca esta caido agora: o modo deus nao levanta ninguem (o /heal levanta)." && So(d2, "[admin] FrmJoca saiu do modo deus.") && !corpoDoJoca.ModoDeus,
					   $"{Ditas(d)} || {Ditas(d2)}");
			corpoDoJoca.ModoDeus = false;   // (se o comando nao desligou -- o modo deus com defeito --, o que vem depois parte do estado certo)

			// ---------------------------------------------------------------- F. os NPCs
			GD.Print("[ferramentas] -- F) os NPCs: /npc, /delnpc e /delnpcs --");
			MoldeDeNpc? chefe = _moldes?.Todos.FirstOrDefault(m => m.EhChefe);
			MoldeDeNpc? lutador = _moldes?.Todos.FirstOrDefault(m => m.Tipo == TipoDeNpc.Lutador);
			MoldeDeNpc? soldado = _moldes?.Todos.FirstOrDefault(m => m.Tipo == TipoDeNpc.Soldado && !m.EhChefe);
			MoldeDeNpc? cidadao = _moldes?.Get("cidadao");
			string[] especiais = ["alma", "patriarca", "rei_vegeta", "supremo_kaioh"];
			if (chefe == null || lutador == null || soldado == null || cidadao == null || especiais.Any(e => _moldes!.Get(e) == null))
				AfirmarFrm("(montagem) o `npcs.json` tem o cidadao, um soldado, um lutador de torneio, um chefe, a alma, o Patriarca, o Rei Vegeta e o Supremo Kaioh", false,
						   $"cidadao {cidadao?.Id}; soldado {soldado?.Id}; lutador {lutador?.Id}; chefe {chefe?.Id}; faltam: {string.Join(", ", especiais.Where(e => _moldes?.Get(e) == null))}");
			else
			{
				var escolhas = new List<(int Quem, string Verbo, List<string> Itens)>();
				EscutaDeEscolhas = escolhas;
				d = Diz("admin_npc");
				EscutaDeEscolhas = escolhasDeAntes;
				string[] listados = d.Count == 1 && d[0].Contains("): ", StringComparison.Ordinal) ? d[0][(d[0].IndexOf("): ", StringComparison.Ordinal) + 3)..].TrimEnd('.').Split(", ") : [];
				AfirmarFrm("**O `/npc` SEM NADA LISTA OS MOLDES** que ele cria, no chat e na lista que o cliente completa: o habitante comum (o cidadao) esta la",
						   listados.Contains("cidadao") && d[0].StartsWith($"[admin] moldes que o /npc cria ({listados.Length}): ", StringComparison.Ordinal)
						   && escolhas.Count == 1 && escolhas[0].Quem == corpoDaAna.Id && escolhas[0].Verbo == "admin_npc" && escolhas[0].Itens.Count == listados.Length
						   && escolhas[0].Itens.Contains($"cidadao|{cidadao.Nome}"), $"{listados.Length} moldes: {string.Join(", ", listados)}; a lista do cliente: {escolhas.Count}");
				AfirmarFrm("...em ordem alfabetica do id", listados.Length > 1 && listados.SequenceEqual(listados.OrderBy(l => l, StringComparer.OrdinalIgnoreCase)), string.Join(", ", listados));
				AfirmarFrm("...os SOLDADOS estao na lista", listados.Contains(soldado.Id));
				AfirmarFrm("...os BICHOS estao na lista", listados.Any(l => _moldes!.Get(l) is { Tipo: TipoDeNpc.Animal }));
				AfirmarFrm("...o CHEFE DE SAGA nao esta", listados.Length > 0 && !listados.Contains(chefe.Id) && !listados.Any(l => _moldes!.Get(l) is { EhChefe: true }));
				AfirmarFrm("...nem o LUTADOR DE TORNEIO, o vilao avulso e o inimigo comum", listados.Length > 0 && !listados.Contains(lutador.Id)
						   && !listados.Any(l => _moldes!.Get(l) is { Tipo: TipoDeNpc.Lutador or TipoDeNpc.Vilao or TipoDeNpc.Inimigo }));
				AfirmarFrm("...nem as ALMAS do Outro Mundo (\"cidadao\" no arquivo, e nascem mortas)", listados.Length > 0 && !listados.Contains("alma") && !listados.Any(l => _moldes!.Get(l) is { Alma: true }));
				AfirmarFrm("...nem os PERSONAGENS DE NOME PROPRIO (o Guru e o Rei Vegeta: \"cidadao\" no arquivo, com um nome so)", listados.Length > 0 && !listados.Contains("patriarca") && !listados.Contains("rei_vegeta"));
				AfirmarFrm("...nem os de NOMES UNICOS que nao sao tropa (os Kaioshin, que o cargo de um jogador tira do mundo)", listados.Length > 0 && !listados.Contains("supremo_kaioh"));

				List<ServerPlayer> DoAdmin() => [.. _players.Values.Where(p => _nascidosDoAdmin.Contains(p.Id))];
				d = Diz("admin_npc", "cidadao|3");
				List<ServerPlayer> tres = DoAdmin();
				AfirmarFrm("**O `/npc` CRIA NPCs AO LADO DE QUEM USA**: `admin_npc [cidadao|3]` poe tres cidadaos na zona da Ana, a poucos tiles dela",
						   tres.Count == 3 && tres.All(n => EhNpcDoMundo(n) && n.Papel!.Molde.Id == "cidadao" && n.Zone.Equals(corpoDaAna.Zone)
															&& (n.Pos - corpoDaAna.Pos).Length <= ZoneCollision.TileSize * 12)
						   && So(d, $"[admin] 3x {cidadao.Nome} (cidadao) ao seu lado."), $"{tres.Count} criados; {Ditas(d)}");
				List<ServerPlayer> comPapel = [.. _players.Values.Where(p => EhNpcDoMundo(p) && p.Papel!.Molde.Id == "cidadao" && p.Zone.Equals(corpoDaAna.Zone)
																			 && (p.Pos - corpoDaAna.Pos).Length <= ZoneCollision.TileSize * 12)];
				AfirmarFrm("...CADA UM COM A SUA SEMENTE: entre os cidadaos ao lado da Ana, nenhum e clone de outro",
						   comPapel.Count >= 3 && comPapel.Select(n => n.Papel!.Semente).Distinct().Count() == comPapel.Count, $"{comPapel.Count} cidadaos por perto, {comPapel.Select(n => n.Papel!.Semente).Distinct().Count()} sementes");
				int antesDoUm = DoAdmin().Count;
				d = Diz("admin_npc", "CIDADAO");
				AfirmarFrm("...sem a quantidade e UM, e o id do molde nao distingue maiusculas", DoAdmin().Count == antesDoUm + 1 && So(d, $"[admin] 1x {cidadao.Nome} (cidadao) ao seu lado."), Ditas(d));
				// (a Ana num lugar ABERTO: os dez tiles em que os NPCs nasceriam -- duas fileiras de cinco, a dois tiles dela -- sao chao)
				ZoneCollision? chaoDaAna = MapaDaZonaOuCatalogo(corpoDaAna.Zone);
				if (chaoDaAna != null)
				{
					int ax = (int)(corpoDaAna.Pos.X / ZoneCollision.TileSize), ay = (int)(corpoDaAna.Pos.Y / ZoneCollision.TileSize);
					(int X, int Y)? aberto = null;
					for (int r = 0; r < 80 && aberto == null; r++)
						for (int dx = -r; dx <= r && aberto == null; dx++)
							for (int dy = -r; dy <= r && aberto == null; dy++)
							{
								int x = ax + dx, y = ay + dy;
								if (x < 1 || y < 1 || x + 7 >= chaoDaAna.Width || y + 2 >= chaoDaAna.Height) continue;
								if (Enumerable.Range(0, 7).All(c => chaoDaAna.ServeDeChao(x + c, y) && chaoDaAna.ServeDeChao(x + c, y + 1))) aberto = (x, y);
							}
					if (aberto is { } la) CravarPosicao(corpoDaAna, chaoDaAna.CentroDaCelula(la.X, la.Y));
				}
				HashSet<int> antesDosDez = [.. _nascidosDoAdmin];
				int antesDoTeto = DoAdmin().Count;
				d = Diz("admin_npc", "cidadao|50");
				AfirmarFrm($"...e o TETO de uma vez: pedir 50 cria {MaxDeNpcsPorComando}",
						   DoAdmin().Count == antesDoTeto + MaxDeNpcsPorComando && So(d, $"[admin] {MaxDeNpcsPorComando}x {cidadao.Nome} (cidadao) ao seu lado."), $"{DoAdmin().Count - antesDoTeto} criados; {Ditas(d)}");
				List<Vec2> lugaresDosDez = [.. Enumerable.Range(0, MaxDeNpcsPorComando)
					.Select(i => corpoDaAna.Pos + new Vec2(ZoneCollision.TileSize * (2 + i % 5), ZoneCollision.TileSize * (i / 5)))
					.Select(p => chaoDaAna?.PontoLivrePerto(p) ?? p)];
				List<Vec2> ondeNasceram = [.. DoAdmin().Where(n => !antesDosDez.Contains(n.Id)).Select(n => n.Pos)];
				AfirmarFrm("...CADA UM NO SEU LUGAR: os dez nascem em duas fileiras de cinco a direita de quem usa (a primeira a dois tiles dele), e EM CHAO ABERTO nenhum dos dez em cima de outro -- junto de parede dois podem dividir o mesmo chao livre",
						   ondeNasceram.Count == MaxDeNpcsPorComando && lugaresDosDez.Distinct().Count() == MaxDeNpcsPorComando && lugaresDosDez.All(ondeNasceram.Contains),
						   $"{ondeNasceram.Count} nascidos em {ondeNasceram.Distinct().Count()} lugares; esperados: {lugaresDosDez.Distinct().Count()} lugares distintos");
				// o nascimento que o `NascerNpc` recusa: aqui, o servidor sem o catalogo de racas (a bancada tira e devolve)
				var racasDoServidor = _racas;
				int corposAntesDaRecusa = _players.Count;
				ulong lugarAntesDaRecusa = _lugarDoAdmin;
				_racas = null;
				try { d = Diz("admin_npc", "cidadao|3"); }
				finally { _racas = racasDoServidor; }
				AfirmarFrm("**O MOLDE QUE NAO NASCE NAO SOME CALADO**: com o nascimento recusado (aqui, o servidor sem o catalogo de racas) ninguem nasce, e a Ana le que parou e onde esta o motivo",
						   _players.Count == corposAntesDaRecusa
						   && So(d, $"[admin] 0x {cidadao.Nome} (cidadao) ao seu lado. Parei ai: o molde nao pode nascer agora (o console do servidor diz por que)."), Ditas(d));
				AfirmarFrm("...e PARA NA PRIMEIRA recusa: dos tres pedidos, so um foi tentado", _lugarDoAdmin == lugarAntesDaRecusa + 1, $"tentados: {_lugarDoAdmin - lugarAntesDaRecusa}");
				string NaoNasce(string id) => $"o molde '{id}' nao nasce por aqui: so habitante comum, bicho e soldado (alma, personagem de nome proprio, chefe, vilao e lutador de torneio tem roteiro proprio).";
				(string Arg, string Recusa, string Oque)[] recusasDoNpc =
				[
					("naoexiste", "nao ha molde 'naoexiste'. /npc sem nada lista os que ha.", "o molde que nao existe"),
					(chefe.Id, NaoNasce(chefe.Id), "o chefe de saga"),
					(lutador.Id + "|2", NaoNasce(lutador.Id), "o lutador de torneio"),
					("alma", NaoNasce("alma"), "a alma do Outro Mundo"),
					("patriarca|1", NaoNasce("patriarca"), "o personagem de nome proprio (o Guru)"),
					("supremo_kaioh", NaoNasce("supremo_kaioh"), "o de nomes unicos que nao e tropa (o Supremo Kaioh)"),
					("cidadao|0", "a quantidade e um numero inteiro, de 1 pra cima.", "a quantidade zero"),
					("cidadao|x", "a quantidade e um numero inteiro, de 1 pra cima.", "a quantidade que nao e numero"),
				];
				foreach ((string arg, string recusa, string oque) in recusasDoNpc)
				{
					int doAdmin = DoAdmin().Count, corpos = _players.Count;
					d = Diz("admin_npc", arg);
					AfirmarFrm($"O `/npc` RECUSA {oque} (`admin_npc [{arg}]`), e ninguem nasce", So(d, recusa) && DoAdmin().Count == doAdmin && _players.Count == corpos, Ditas(d));
				}

				// as ferramentas da ficha num NPC (pelo id dele, o do alvo marcado), e as que so valem pra jogador. (Sem NPC de admin no mundo
				// a bancada poe um por conta propria: o que se mede daqui ate o `/delnpc` nao depende de o `/npc` ter criado.)
				if (tres.Count == 0 && NascerNpc("cidadao", corpoDaAna.Zone, corpoDaAna.Pos + new Vec2(ZoneCollision.TileSize * 2, 0), 7_957_100) is { } posto)
				{
					daBancada.Add(posto);
					_nascidosDoAdmin.Add(posto.Id);
					tres.Add(posto);
				}
				if (tres.Count == 0) { AfirmarFrm("(montagem) ha um NPC de admin no mundo pra medir as ferramentas nele", false); return; }
				ServerPlayer npc = tres[0];
				string idN = npc.Id.ToString();
				GainKnobs.TopBP = 1000;
				d = Diz("admin_por", $"{idN}|BP|50000");
				GainKnobs.TopBP = 1e12;
				d2 = Diz("admin_ver", $"{idN}|BP");
				AfirmarFrm("O `/set` E O `/get` VALEM NUM NPC (o alvo marcado): o BP dele vai pra 50000 -- e o BP de um corpo sem dono acima do maior do servidor NAO avisa (o maior e so de quem joga)",
						   Math.Abs(npc.Ficha.BP - 50000) < 1e-9 && d.Count == 1 && d[0].StartsWith($"[admin] {npc.Name}: BP: ", StringComparison.Ordinal)
						   && d[0].EndsWith(" -> 50000", StringComparison.Ordinal) && So(d2, $"[admin] {npc.Name}: BP = 50000"), $"{Ditas(d)} || {Ditas(d2)}");
				string semDono = $"{npc.Name} nao e um jogador -- e um corpo sem dono.";
				double zeniDoNpc = npc.Ficha.Zeni;
				int naMochila = npc.Mochila.Ocupados;
				ZoneKey zonaDoNpc = npc.Zone;
				npc.Mochila.Guardar("Senzu", 1);
				naMochila = npc.Mochila.Ocupados;
				d = Diz("admin_zeni", $"{idN}|500");
				AfirmarFrm("**O `/zeni` SO VALE PRA JOGADOR**: num corpo sem dono a Ana le que ele nao e um jogador, e o bolso dele nao muda", So(d, semDono) && npc.Ficha.Zeni.Equals(zeniDoNpc), Ditas(d));
				d = Diz("admin_item_dar", $"{idN}|Senzu|1");
				AfirmarFrm("**O `/giveitem` SO VALE PRA JOGADOR**: a mochila do corpo sem dono nao ganha nada", So(d, semDono) && npc.Mochila.Quantos("Senzu") == 1, Ditas(d));
				npc.Mochila.Tirar("Senzu", int.MaxValue);
				npc.Mochila.Guardar("Senzu", 1);
				naMochila = npc.Mochila.Ocupados;
				d = Diz("admin_item_tirar", $"{idN}|Senzu|1");
				AfirmarFrm("**O `/removeitem` SO VALE PRA JOGADOR**: a mochila do corpo sem dono nao perde nada", So(d, semDono) && npc.Mochila.Quantos("Senzu") == 1 && npc.Mochila.Ocupados == naMochila, Ditas(d));
				d = Diz("admin_deus", idN);
				AfirmarFrm("**O `/god` SO VALE PRA JOGADOR**: o corpo sem dono nao entra no modo deus", So(d, semDono) && !npc.ModoDeus, Ditas(d));
				d = Diz("admin_planeta", $"{idN}|Namek");
				AfirmarFrm("**O `/planet` SO VALE PRA JOGADOR**: o corpo sem dono fica onde esta", So(d, semDono) && npc.Zone.Equals(zonaDoNpc), Ditas(d));

				// apagar
				ServerPlayer? natural = NascerNpc("cidadao", corpoDaAna.Zone, corpoDaAna.Pos + new Vec2(0, ZoneCollision.TileSize * 4), 7_957_101);
				if (natural != null) daBancada.Add(natural);
				string nomeDoNpc = npc.Name;
				d = Diz("admin_npc_apagar", idN);
				AfirmarFrm("**O `/delnpc` APAGA UM NPC CRIADO POR ADMIN**: `admin_npc_apagar [id dele]` o tira do mundo, e a Ana le quem foi",
						   !_players.ContainsKey(npc.Id) && !_nascidosDoAdmin.Contains(npc.Id) && So(d, $"[admin] {nomeDoNpc} foi apagado."), Ditas(d));
				const string MarqueUmNpc = "marque um NPC antes (duplo clique nele) e use /delnpc alvo -- jogador nao se apaga.";
				d = Diz("admin_npc_apagar", idJ);
				AfirmarFrm("**...E SO ELE: O JOGADOR NAO SE APAGA**", So(d, MarqueUmNpc) && _players.ContainsKey(corpoDoJoca.Id), Ditas(d));
				d = Diz("admin_npc_apagar", "");
				AfirmarFrm("...sem alvo, a Ana le que precisa marcar um NPC", So(d, MarqueUmNpc), Ditas(d));
				d = Diz("admin_npc_apagar", "99999");
				AfirmarFrm("...o id de quem ja saiu e uma recusa so no `/delnpc`", So(d, QuemSaiu), Ditas(d));
				d = natural == null ? [] : Diz("admin_npc_apagar", natural.Id.ToString());
				AfirmarFrm("**...E O NPC QUE NAO FOI CRIADO POR ADMIN FICA NO MUNDO**: esse sai pelo caminho de sempre",
						   natural != null && _players.ContainsKey(natural.Id) && So(d, $"{natural.Name} nao foi criado por um admin (o /npc): esse sai pelo caminho de sempre (/kill alvo)."), Ditas(d));
				// (o que se mede no `/delnpcs` nao depende de o `/npc` ter criado: sem NPC de admin no mundo, a bancada poe um por conta propria)
				if (DoAdmin().Count == 0 && NascerNpc("cidadao", corpoDaAna.Zone, corpoDaAna.Pos + new Vec2(ZoneCollision.TileSize * 3, ZoneCollision.TileSize), 7_957_103) is { } outro)
				{
					daBancada.Add(outro);
					_nascidosDoAdmin.Add(outro.Id);
				}
				// (um NPC de admin sai do mundo por fora -- morreu, por exemplo --, e o id dele fica velho na lista dos criados)
				if (DoAdmin().Count > 1) RemoverNpc(DoAdmin()[0]);
				List<ServerPlayer> restantes = DoAdmin();
				int velhos = _nascidosDoAdmin.Count - restantes.Count;
				d = Diz("admin_npcs_apagar");
				AfirmarFrm("**O `/delnpcs` APAGA TODOS OS DE ADMIN**: nenhum dos que restavam continua no mundo",
						   restantes.Count > 0 && restantes.All(n => !_players.ContainsKey(n.Id)), $"restavam {restantes.Count}");
				AfirmarFrm("...e a conta do `/delnpcs` e a dos corpos que ESTAVAM no mundo: o que ja tinha saido por fora (o id velho na lista dos criados) nao entra",
						   velhos > 0 && So(d, $"[admin] {restantes.Count} NPC(s) de admin apagado(s)."), $"ids velhos na lista: {velhos}; {Ditas(d)}");
				AfirmarFrm("...E SO ELES: o NPC que nao foi criado por admin continua no mundo", natural != null && _players.ContainsKey(natural.Id));
				d = Diz("admin_npcs_apagar");
				AfirmarFrm("...a lista dos criados fica vazia, e da segunda vez nao ha o que apagar", _nascidosDoAdmin.Count == 0 && So(d, "[admin] 0 NPC(s) de admin apagado(s)."), Ditas(d));
			}

			// ---------------------------------------------------------------- D. os lugares
			GD.Print("[ferramentas] -- D) os lugares: /planet e /pos --");
			ZoneCollision? mapa = MapaDaZonaOuCatalogo(corpoDaAna.Zone);
			if (mapa == null) AfirmarFrm("(montagem) a zona da Ana tem mapa", false, corpoDaAna.Zone.ToString());
			else
			{
				int cx = (int)(corpoDaAna.Pos.X / ZoneCollision.TileSize), cy = (int)(corpoDaAna.Pos.Y / ZoneCollision.TileSize);
				(int X, int Y)? chao = null, parede = null;
				for (int r = 3; r < 80 && (chao == null || parede == null); r++)
					for (int dx = -r; dx <= r; dx++)
						for (int dy = -r; dy <= r; dy++)
						{
							int x = cx + dx, y = cy + dy;
							if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r || x < 0 || y < 0 || x >= mapa.Width || y >= mapa.Height) continue;
							if (mapa.ServeDeChao(x, y)) chao ??= (x, y);
							else parede ??= (x, y);
						}
				if (chao is not { } livre || parede is not { } fechada) AfirmarFrm("(montagem) ha um tile de chao e um que nao e chao perto da Ana", false, $"chao {chao}; fechado {parede}");
				else
				{
					d = Diz("admin_tile", $"{livre.X} {livre.Y}");
					AfirmarFrm("**O `/pos` LEVA A UM TILE DESTA ZONA**: `admin_tile [x y]` poe a Ana no centro do tile pedido",
							   corpoDaAna.Pos.Equals(mapa.CentroDaCelula(livre.X, livre.Y)) && So(d, $"[admin] voce esta no tile {livre.X},{livre.Y}."), $"{corpoDaAna.Pos}; {Ditas(d)}");
					d = Diz("admin_tile", $"{fechada.X} {fechada.Y}");
					int tx = (int)(corpoDaAna.Pos.X / ZoneCollision.TileSize), ty = (int)(corpoDaAna.Pos.Y / ZoneCollision.TileSize);
					AfirmarFrm("**...O TILE QUE NAO E CHAO VIRA O CHAO LIVRE MAIS PERTO**, e a Ana le onde ficou",
							   (tx != fechada.X || ty != fechada.Y) && mapa.ServeDeChao(tx, ty)
							   && So(d, $"[admin] o tile {fechada.X},{fechada.Y} nao e chao (parede, agua ou a borda): voce ficou no chao livre mais perto, em {tx},{ty}."), Ditas(d));
					const string DigaOTile = "diga o tile: /pos <x> <y> (dois numeros inteiros).";
					string foraDoMapa = $"o mapa daqui vai de 0,0 a {mapa.Width - 1},{mapa.Height - 1}.";
					(string Arg, string Recusa)[] recusasDoTile =
					[
						("a b", DigaOTile), ("5", DigaOTile), ("1 2 3", DigaOTile), ("1.5 2", DigaOTile), ("", DigaOTile),
						("-1 5", foraDoMapa), ($"5 {mapa.Height}", foraDoMapa), ($"{mapa.Width} 5", foraDoMapa), ("5 -1", foraDoMapa),
					];
					foreach ((string arg, string recusa) in recusasDoTile)
					{
						Vec2 onde = corpoDaAna.Pos;
						d = Diz("admin_tile", arg);
						AfirmarFrm($"O `/pos` RECUSA `admin_tile [{arg}]` (o que nao sao dois inteiros, ou o tile fora do mapa), e a Ana nao sai do lugar", So(d, recusa) && corpoDaAna.Pos.Equals(onde), Ditas(d));
					}

					// o NPC criado nasce no CHAO: a Ana num tile de chao cujo vizinho a dois passos (onde o primeiro NPC nasceria) nao e chao
					(int X, int Y)? beira = null;
					for (int r = 0; r < 80 && beira == null; r++)
						for (int dx = -r; dx <= r && beira == null; dx++)
							for (int dy = -r; dy <= r && beira == null; dy++)
							{
								int x = cx + dx, y = cy + dy;
								if (x < 1 || y < 1 || x + 2 >= mapa.Width - 1 || y >= mapa.Height - 1) continue;
								if (mapa.ServeDeChao(x, y) && !mapa.ServeDeChao(x + 2, y)) beira = (x, y);
							}
					if (beira is not { } junto) AfirmarFrm("(montagem) ha um tile de chao com o tile a dois passos fechado, perto da Ana", false);
					else
					{
						Diz("admin_tile", $"{junto.X} {junto.Y}");
						HashSet<int> antesDoNpc = [.. _nascidosDoAdmin];
						d = Diz("admin_npc", "cidadao");
						ServerPlayer? nascido = _players.Values.FirstOrDefault(p => _nascidosDoAdmin.Contains(p.Id) && !antesDoNpc.Contains(p.Id));
						int nx = nascido == null ? -1 : (int)(nascido.Pos.X / ZoneCollision.TileSize), ny = nascido == null ? -1 : (int)(nascido.Pos.Y / ZoneCollision.TileSize);
						AfirmarFrm("**O NPC NASCE NO CHAO**: com o tile em que ele nasceria fechado (parede, agua ou a borda, a dois passos da Ana), ele nasce no chao livre mais perto",
								   corpoDaAna.Pos.Equals(mapa.CentroDaCelula(junto.X, junto.Y)) && nascido != null && mapa.ServeDeChao(nx, ny) && (nx != junto.X + 2 || ny != junto.Y),
								   $"a Ana em {junto.X},{junto.Y}; o NPC em {nx},{ny}; {Ditas(d)}");
					}
				}
			}

			ZoneKey terra = corpoDaAna.Zone;
			ZoneKey namek = ZoneKey.Premade("Namek");
			d = Diz("admin_planeta", "0|namek");
			AfirmarFrm("**O `/planet` LEVA AO PONTO DE CHEGADA DE UM PLANETA**: `admin_planeta [0|namek]` poe a Ana em Namek -- na zona de nome CANONICO (\"Namek\", e nao uma zona fantasma \"namek\")",
					   corpoDaAna.Zone.Equals(namek) && corpoDaAna.Zone.Name == "Namek" && corpoDaAna.Pos.Equals(PontoDeNascimento(namek)) && d.Contains("[admin] FrmAna foi pra Namek."),
					   $"zona {corpoDaAna.Zone}; {Ditas(d)}");
			falasDoJoca = joca.Falas.Count;
			d = Diz("admin_planeta", $"{idJ}|Namek");
			AfirmarFrm("...de OUTRO jogador pelo id: o Joca vai pra Namek, e nenhuma linha que ele recebe fala em admin",
					   corpoDoJoca.Zone.Equals(namek) && d.Contains("[admin] FrmJoca foi pra Namek.")
					   && !joca.Falas.Skip(falasDoJoca).Any(f => f.Texto.Contains("admin", StringComparison.OrdinalIgnoreCase)), Ditas(d));
			string osLugares = "Os lugares: " + string.Join(", ", LugaresDoAdmin.Todos) + ".";
			ZoneKey ondeAAnaEsta = corpoDaAna.Zone;
			d = Diz("admin_planeta", "0|Xyz");
			AfirmarFrm("O `/planet` RECUSA o lugar que nao conhece, e lista os que ha", So(d, "nao conheco o lugar 'Xyz'. " + osLugares) && corpoDaAna.Zone.Equals(ondeAAnaEsta), Ditas(d));
			d = Diz("admin_planeta", $"0|{SalaDoTempo.Zona}");
			AfirmarFrm("...e o lugar que EXISTE no catalogo de zonas e nao esta na lista (a Sala do Tempo, que tem regra de entrada propria)",
					   _catalogo?.Get(SalaDoTempo.Zona) != null && So(d, $"nao conheco o lugar '{SalaDoTempo.Zona}'. " + osLugares) && corpoDaAna.Zone.Equals(ondeAAnaEsta), Ditas(d));
			d = Diz("admin_planeta", "0|");
			d2 = Diz("admin_planeta", "0");
			AfirmarFrm("...a falta do lugar lista os que ha", So(d, osLugares) && So(d2, osLugares) && corpoDaAna.Zone.Equals(ondeAAnaEsta), $"{Ditas(d)} || {Ditas(d2)}");
			d = Diz("admin_planeta", "99999|Earth");
			AfirmarFrm("...e o id de quem ja saiu nao leva ninguem, nem quem usa", So(d, QuemSaiu) && corpoDaAna.Zone.Equals(ondeAAnaEsta), Ditas(d));
			// o planeta destruido
			ZoneKey vegeta = ZoneKey.Premade("Vegeta");
			if (ChaveDePlaneta.Da(vegeta) is not { } chaveDeVegeta || ZonaMorta(vegeta)) AfirmarFrm("(montagem) Vegeta tem chave de planeta e esta vivo", false);
			else
			{
				_mortos.Por(new EstadoDaMorte { Chave = chaveDeVegeta.Texto, Nome = "Vegeta", Fase = FaseDaMorte.Destruido, Motivo = "bancada das ferramentas" });
				planetaMorto = chaveDeVegeta;
				d = Diz("admin_planeta", "0|Vegeta");
				_mortos.Tirar(chaveDeVegeta);
				planetaMorto = null;
				d2 = Diz("admin_planeta", "0|Vegeta");
				AfirmarFrm("**O `/planet` NAO LEVA A UM PLANETA DESTRUIDO**: com Vegeta na lista de mortos a Ana le que precisa restaura-lo e fica em Namek; restaurado, ela vai",
						   So(d, "Vegeta foi destruido: restaure o planeta antes (/restoreplanet).") && d2.Contains("[admin] FrmAna foi pra Vegeta.") && corpoDaAna.Zone.Equals(vegeta),
						   $"{Ditas(d)} || {Ditas(d2)}");
			}
			// quem o jogo nao deixa sair de onde esta
			ZoneKey ondeOJocaEsta = corpoDoJoca.Zone;
			corpoDoJoca.Selo.Preso = true;
			d = Diz("admin_planeta", $"{idJ}|Earth");
			corpoDoJoca.Selo.Preso = false;
			AfirmarFrm("**...NEM TIRA DO LUGAR QUEM O JOGO PRENDE** (o selado, a Sala do Tempo, a mente): o Joca selado fica onde esta, e a Ana le por que",
					   So(d, "FrmJoca nao sai de onde esta -- daqui de dentro não: você está selado.") && corpoDoJoca.Zone.Equals(ondeOJocaEsta), Ditas(d));

			// o teto do povoamento: enche a zona em que a Ana esta (Vegeta, ou Namek se a montagem de cima falhou) e pede mais
			foreach (int id in _nascidosDoAdmin.ToList()) if (_players.TryGetValue(id, out ServerPlayer? sobra) && EhNpcDoMundo(sobra)) RemoverNpc(sobra);
			_nascidosDoAdmin.Clear();
			ZoneKey cheia = corpoDaAna.Zone;
			ulong lugar = 7_957_200;
			for (int i = 0; i < Povoamento.MaxPorZona + 20 && CabeMaisUmCorpo(cheia, Povoamento.MaxPorZona, Povoamento.MaxNoServidor, out _); i++)
				if (NascerNpc("cidadao", cheia, corpoDaAna.Pos + new Vec2(ZoneCollision.TileSize * (3 + i % 20), ZoneCollision.TileSize * (3 + i / 20)), ++lugar) is { } mais) daBancada.Add(mais);
			bool lotou = !CabeMaisUmCorpo(cheia, Povoamento.MaxPorZona, Povoamento.MaxNoServidor, out string porqueNaoCabe);
			int corposNoMundo = _players.Count;
			d = Diz("admin_npc", "cidadao|2");
			AfirmarFrm("**O `/npc` RESPEITA O TETO DO POVOAMENTO**: com a zona lotada ninguem nasce, e a Ana le por que parou",
					   lotou && _players.Count == corposNoMundo && _nascidosDoAdmin.Count == 0 && d.Count == 1
					   && d[0].StartsWith("[admin] 0x ", StringComparison.Ordinal) && d[0].EndsWith(" Parei ai: " + porqueNaoCabe, StringComparison.Ordinal), $"lotou: {lotou}; {Ditas(d)}");
			foreach (ServerPlayer p in daBancada) if (_players.ContainsKey(p.Id)) RemoverNpc(p);
			daBancada.Clear();

			// o bicho so nasce onde ha fauna
			MoldeDeNpc? bicho = _moldes?.Todos.FirstOrDefault(m => m.Tipo == TipoDeNpc.Animal);
			ZoneKey semFauna = ZoneKey.Premade("Lookout");
			if (bicho == null || RecebeFauna(semFauna) || !RecebeFauna(terra)) AfirmarFrm("(montagem) ha um molde de bicho, a Terra tem fauna e o Lookout nao", false, $"bicho: {bicho?.Id}");
			else
			{
				MoveToZone(corpoDaAna.Id, semFauna, PontoDeNascimento(semFauna));
				int corposAntes = _players.Count;
				d = Diz("admin_npc", bicho.Id + "|2");
				bool ninguem = _players.Count == corposAntes;
				MoveToZone(corpoDaAna.Id, terra, PontoDeNascimento(terra));
				corposAntes = _players.Count;
				d2 = Diz("admin_npc", bicho.Id);
				AfirmarFrm("**O BICHO SO NASCE ONDE HA FAUNA**: no Lookout o `/npc` de um bicho e recusado (o tique dos animais o tiraria no segundo seguinte) e ninguem nasce; na Terra, nasce",
						   ninguem && So(d, $"aqui nao ha fauna: o bicho '{bicho.Id}' sumiria no segundo seguinte. Crie-o num planeta com bichos.")
						   && _players.Count == corposAntes + 1 && So(d2, $"[admin] 1x {bicho.Nome} ({bicho.Id}) ao seu lado."), $"{Ditas(d)} || {Ditas(d2)}");
			}

			// o habitante que tira a raca do BERCO do lugar (o `cidadao`) so nasce onde ha raca nativa; o bicho nao pede raca. Arconia e
			// planeta (tem fauna) e nenhuma raca tem berco la.
			ZoneKey semBerco = ZoneKey.Premade("Arconia");
			if (bicho == null || cidadao == null || _racas == null || !RecebeFauna(semBerco) || SorteioDeNpc.RacasPossiveis(cidadao, semBerco.Name, _racas).Length > 0)
				AfirmarFrm("(montagem) Arconia tem fauna e nenhuma raca com berco la, e ha um molde de bicho e o cidadao", false, $"fauna em Arconia: {RecebeFauna(semBerco)}");
			else
			{
				MoveToZone(corpoDaAna.Id, semBerco, PontoDeNascimento(semBerco));
				int corposEmArconia = _players.Count;
				d = Diz("admin_npc", "cidadao|2");
				bool ninguemNasceu = _players.Count == corposEmArconia;
				d2 = Diz("admin_npc", bicho.Id);
				bool nasceuOBicho = _players.Count == corposEmArconia + 1;
				MoveToZone(corpoDaAna.Id, terra, PontoDeNascimento(terra));
				AfirmarFrm("**O HABITANTE SO NASCE ONDE HA RACA NATIVA**: em Arconia (nenhuma raca tem berco la, e o cidadao tira a raca do berco) o `/npc cidadao` e recusado com o motivo, e ninguem nasce",
						   ninguemNasceu && So(d, "aqui nao nasce 'cidadao': nenhuma raca tem berco neste lugar, e o molde nao traz as dele. Crie-o num planeta habitado."), Ditas(d));
				AfirmarFrm("(o contra-exemplo) ...o bicho nao precisa de raca: no mesmo lugar, o `/npc` de um bicho cria o bicho",
						   nasceuOBicho && So(d2, $"[admin] 1x {bicho.Nome} ({bicho.Id}) ao seu lado."), Ditas(d2));
			}
			// o espaco nao tem tiles
			ZoneKey espaco = Espaco.Zona(SeedDoUniverso);
			MoveToZone(corpoDaAna.Id, espaco, corpoDaAna.Pos);
			Vec2 noEspaco = corpoDaAna.Pos;
			d = Diz("admin_tile", "5 5");
			AfirmarFrm("O `/pos` NAO VALE NO ESPACO: la nao ha tiles, e a Ana nao sai do lugar",
					   corpoDaAna.Zone.Equals(espaco) && So(d, "aqui nao ha tiles (o espaco, ou um lugar sem mapa).") && corpoDaAna.Pos.Equals(noEspaco),
					   $"zona {corpoDaAna.Zone}; o espaco tem mapa: {MapaDaZonaOuCatalogo(espaco) != null}; {Ditas(d)}");
			d = Diz("admin_planeta", "0|Earth");
			AfirmarFrm("...e o `/planet` traz de volta do espaco: a Ana esta na Terra", corpoDaAna.Zone.Equals(terra) && d.Contains("[admin] FrmAna foi pra Earth."), $"zona {corpoDaAna.Zone}; {Ditas(d)}");

			// ---------------------------------------------------------------- H. os mortos
			GD.Print("[ferramentas] -- H) os mortos: /planet com um morto e /reviveall --");
			d = Diz("admin_reviver_todos");
			AfirmarFrm("O `/reviveall` SEM MORTO NENHUM nao levanta ninguem", So(d, "[admin] 0 morto(s) de pe."), Ditas(d));
			corpoDoJoca.Combate.Carencia = 0;
			bool morreuDeVerdade = corpoDoJoca.Combate.Morrer();
			AfirmarFrm("(o contra-exemplo da morte negada) FORA DO MODO DEUS O JOCA MORRE: o `Morrer` devolve verdadeiro", morreuDeVerdade && corpoDoJoca.Ficha.dead);
			ZoneKey ondeOMortoEsta = corpoDoJoca.Zone;
			d = Diz("admin_planeta", $"{idJ}|Earth");
			AfirmarFrm("**O `/planet` NAO LEVA UM MORTO PRA JUNTO DOS VIVOS**: morto, o Joca fica onde esta, e a Ana le por que",
					   corpoDoJoca.Ficha.dead && So(d, "FrmJoca esta morto: a alma so fica de pe no Outro Mundo (Afterlife, Heaven, Hell).") && corpoDoJoca.Zone.Equals(ondeOMortoEsta),
					   $"zona {corpoDoJoca.Zone}; {Ditas(d)}");
			// (a Ana morta tambem: quem usa e levantado junto, e nao le a frase de quem e levantado. A frase da morte dela chega ANTES de a
			// bancada contar as linhas do comando.)
			// (um NPC morto no mundo, antes de a Ana morrer: o `/reviveall` e so de jogador. Ele nasce na TERRA, e nao onde a Ana estiver: num
			// jogo em que o `/planet` nao a trouxe de volta ela esta no espaco, e la nenhum habitante nasce)
			ServerPlayer? npcMorto = NascerNpc("cidadao", terra, PontoDeNascimento(terra) + new Vec2(ZoneCollision.TileSize * 3, 0), 7_957_300);
			if (npcMorto != null)
			{
				daBancada.Add(npcMorto);
				npcMorto.Combate.Morrer(ignorarSeguro: true);
			}
			int falasDaAna = ana.Falas.Count;
			corpoDaAna.Combate.Morrer(ignorarSeguro: true);
			mesa.Bombeia(() => ana.Falas.Count > falasDaAna, 2000);
			mesa.Bombeia(() => false, 40);
			falasDoJoca = joca.Falas.Count;
			d = Diz("admin_reviver_todos");
			mesa.Bombeia(() => joca.Falas.Count > falasDoJoca, 2000);
			List<string> lidasPeloJoca = [.. joca.Falas.Skip(falasDoJoca).Select(f => f.Texto)];
			AfirmarFrm("**O `/reviveall` POE DE PE TODO JOGADOR MORTO**: o Joca e a Ana (morta pela bancada) voltam a viver", !corpoDoJoca.Ficha.dead && !corpoDaAna.Ficha.dead,
					   $"morto o Joca: {corpoDoJoca.Ficha.dead}; morta a Ana: {corpoDaAna.Ficha.dead}");
			AfirmarFrm("...a Ana le quantos levantou, numa linha so: quem usa nao le a frase de quem e levantado", So(d, "[admin] 2 morto(s) de pe."), Ditas(d));
			AfirmarFrm("**...E SO JOGADOR**: o NPC morto pela bancada continua morto, e nao entra na conta", npcMorto != null && _players.ContainsKey(npcMorto.Id) && npcMorto.Ficha.dead,
					   $"o NPC: {(npcMorto == null ? "nao nasceu" : !_players.ContainsKey(npcMorto.Id) ? "saiu do mundo" : npcMorto.Ficha.dead ? "morto" : "vivo")}");
			AfirmarFrm("...e o Joca le \"voce volta a si.\", e nada que fale em admin",
					   lidasPeloJoca.Contains("voce volta a si.") && !lidasPeloJoca.Any(t => t.Contains("admin", StringComparison.OrdinalIgnoreCase)), $"o Joca leu: {Ditas(lidasPeloJoca)}");

			// ---------------------------------------------------------------- I. o aviso, o alvo e quem nao e admin
			GD.Print("[ferramentas] -- I) o aviso dos outros admins, o que o alvo le e quem nao e admin --");
			List<string> avisos = [.. bia.Falas.Select(f => f.Texto).Where(t => t.StartsWith("[admin] FrmAna usou ", StringComparison.Ordinal)).Select(t => t["[admin] FrmAna usou ".Length..])];
			string[] esperados =
			[
				"/get BP FrmAna", "/set BP 5000 FrmJoca", "/bp 123456 FrmAna", "/bprecord", "/bprecord recalcular", "/bprecord RECALCULAR", "/zeni 500 FrmJoca", "/giveitem senzu 3 FrmJoca",
				"/giveitem Senzu FrmJoca", "/removeitem senzu 2 FrmJoca", "/settime 18", "/god FrmJoca", "/god", "/npc", "/npc cidadao 3", "/delnpcs", "/planet namek FrmAna",
				"/planet Namek FrmJoca", "/reviveall",
			];
			List<string> faltam = [.. esperados.Where(e => !avisos.Contains(e))];
			AfirmarFrm("**A OUTRA ADMIN LE O AVISO DE CADA FERRAMENTA**, com o comando como se digita (os pedacos na ordem de digitar, o id trocado pelo nome)",
					   faltam.Count == 0, $"faltam: {string.Join("; ", faltam)}");
			AfirmarFrm("(montagem) toda resposta chegou: a sentinela que a bancada manda atras de cada comando da Ana voltou sempre", sentinelaChegou);
			AfirmarFrm("...UM AVISO POR COMANDO, usado ou recusado: a Bia leu tantos avisos quantos comandos a Ana mandou",
					   Avisos(bia) - avisosDeAntes == mandados && avisos.Count(a => a.StartsWith("/pos ", StringComparison.Ordinal)) >= 2
					   && avisos.Any(a => a.StartsWith("/delnpc #", StringComparison.Ordinal)), $"avisos: {Avisos(bia) - avisosDeAntes}; comandos: {mandados}");
			List<string> comAdmin = [.. joca.Falas.Select(f => f.Texto).Where(t => t.Contains("admin", StringComparison.OrdinalIgnoreCase))];
			AfirmarFrm("**O ALVO NAO LEU NADA QUE FALE EM ADMIN**: em toda a bancada, nenhuma linha com \"admin\" chegou na conexao do Joca",
					   comAdmin.Count == 0, $"linhas com \"admin\" no Joca: {Ditas(comAdmin)}");
			double bpDoJoca = corpoDoJoca.Ficha.BP;
			int avisosAntesDoJoca = Avisos(bia) + Avisos(ana), criadosAntesDoJoca = _nascidosDoAdmin.Count;
			double zeniAntesDoJoca = corpoDoJoca.Ficha.Zeni;
			foreach ((string cmd, string arg) in new[] { ("admin_por", $"{idJ}|BP|999999"), ("admin_zeni", $"{idJ}|999"), ("admin_deus", idJ), ("admin_npc", "cidadao|2"), ("admin_hora", "12") })
				Verbo(joca, cmd, arg);
			mesa.Bombeia(() => Ouviu(joca, "isso e coisa de administrador.") >= 5, 5000);
			mesa.Bombeia(() => false, 40);
			AfirmarFrm("**QUEM NAO E ADMIN NAO USA AS FERRAMENTAS**: os cinco comandos do Joca sao recusados (\"isso e coisa de administrador.\"), nada muda e nenhum admin e avisado",
					   Ouviu(joca, "isso e coisa de administrador.") == 5 && corpoDoJoca.Ficha.BP.Equals(bpDoJoca) && corpoDoJoca.Ficha.Zeni.Equals(zeniAntesDoJoca) && !corpoDoJoca.ModoDeus
					   && _nascidosDoAdmin.Count == criadosAntesDoJoca && Avisos(bia) + Avisos(ana) == avisosAntesDoJoca,
					   $"recusas: {Ouviu(joca, "isso e coisa de administrador.")}; BP {corpoDoJoca.Ficha.BP:0.###} (era {bpDoJoca:0.###}); zeni {corpoDoJoca.Ficha.Zeni:0}; criados {_nascidosDoAdmin.Count} (eram {criadosAntesDoJoca})");

			// ---------------------------------------------------------------- o modo deus sai com o relog
			Diz("admin_deus", idJ);
			bool ligado = corpoDoJoca.ModoDeus;
			bool saiuOJoca = mesa.SaiDoJogo(joca, contaDoJoca);
			ServerPlayer? deVolta = mesa.EntraNoMundo(joca, contaDoJoca, "FrmJoca");
			AfirmarFrm("O MODO DEUS NAO VAI PRO SAVE: ligado no Joca, ele sai do jogo e volta -- e o corpo novo nao esta no modo deus",
					   ligado && saiuOJoca && deVolta != null && !deVolta.ModoDeus, $"ligado: {ligado}; saiu: {saiuOJoca}; voltou: {deVolta != null}");
		}
		catch (Exception e)
		{
			AfirmarFrm("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			EscutaDeEscolhas = escolhasDeAntes;
			GainKnobs.TopBP = topBpDeAntes;
			_adiantoDoCeu = adiantoDeAntes;
			if (idDoFundido != 0) _fundidos.Remove(idDoFundido);
			if (possuido != null) possuido.CorpoDaPosse = null;
			if (planetaMorto is { } morto) _mortos.Tirar(morto);
			foreach (ServerPlayer p in daBancada) if (_players.ContainsKey(p.Id)) RemoverNpc(p);
			foreach (int id in _nascidosDoAdmin.ToList()) if (_players.TryGetValue(id, out ServerPlayer? npc) && EhNpcDoMundo(npc)) RemoverNpc(npc);
			_nascidosDoAdmin.Clear();
			mesa.Fecha();
			ApagarContasDaBancadaDasFerramentas();
			DevolverAPastaLgn(caminhoDoAdminLog, adminLogDeAntes, null, []);
			_frmRodando = false;
			GD.Print($"[ferramentas] ================ {_frmOk} OK, {_frmFalhou} FALHA(S) ================");
		}
	}

	private void ApagarContasDaBancadaDasFerramentas()
	{
		if (_store == null) return;
		foreach (string conta in ContasDaBancadaDasFerramentas)
			foreach (string sufixo in new[] { ".json", ".json.tmp" })
				try
				{
					string caminho = Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + sufixo);
					if (File.Exists(caminho)) File.Delete(caminho);
				}
				catch (Exception e) { GD.PushWarning($"[ferramentas] nao apaguei '{conta}{sufixo}': {e.Message}"); }
	}

	/// <summary>A primeira metade: os campos da ficha, os itens e os lugares -- sem jogador nenhum.</summary>
	private void AsFerramentasNoCore()
	{
		GD.Print("[ferramentas] -- 1) O CORE: a ficha pelo nome do campo, os itens que se dao e os lugares --");
		var f = new Fighter();

		// (2026-12-15, o pedido 401) O mesmo teto por estudo, pela volta de um save e pelo editor.
		var aluno401 = new Fighter { techskill = 98, techmod = 1 };
		int varios401 = aluno401.Estudar(1e12);
		AfirmarFrm("T401.1. um estudo grande para no nivel 100 e o proximo nao acumula XP",
			varios401 == 2 && aluno401.Estudar(1e12) == 0 && aluno401.techskill == 100 && aluno401.techXp == 0,
			$"subiu {varios401}, nivel {aluno401.techskill}, xp {aluno401.techXp}");
		aluno401.techskill = 99.5;
		AfirmarFrm("T401.2. estudo fracionario guarda o XP normal ate o ultimo ponto e descarta a sobra",
			aluno401.Estudar(10) == 0 && aluno401.techXp == 10 && aluno401.Estudar(aluno401.TechXpDoProximo()) == 1
			&& aluno401.techskill == 100 && aluno401.techXp == 0, $"nivel {aluno401.techskill}, xp {aluno401.techXp}");
		var antigo401 = System.Text.Json.JsonSerializer.Deserialize<Fighter>(
			"{\"techskill\":1378,\"techXp\":910639,\"Zeni\":184854758,\"Recursos\":41356530}", CopiaDeFicha)!;
		var normal401 = System.Text.Json.JsonSerializer.Deserialize<Fighter>("{\"techXp\":21,\"techskill\":42.5}", CopiaDeFicha)!;
		AfirmarFrm("T401.3. o save antigo de 1378 volta a 100 sem perder a carteira e a ficha abaixo do teto mantem nivel e XP",
			antigo401.techskill == 100 && antigo401.techXp == 0 && antigo401.Zeni == 184854758 && antigo401.Recursos == 41356530
			&& normal401.techskill == 42.5 && normal401.techXp == 21, $"nivel {antigo401.techskill}, xp {antigo401.techXp}");
		AfirmarFrm("T401.4. o editor aceita 100, recusa acima e nao arma XP no teto",
			CamposDaFicha.Por(normal401, "techskill", "100", out _, out _) == null && normal401.techskill == 100 && normal401.techXp == 0
			&& CamposDaFicha.Por(normal401, "techskill", "101", out _, out _) != null && normal401.techskill == 100
			&& CamposDaFicha.Por(normal401, "techXp", "73", out _, out _) == null && normal401.techXp == 0,
			$"nivel {normal401.techskill}, xp {normal401.techXp}");

		// ---------------------------------------------------------------- ler
		AfirmarFrm("LER UM CAMPO: o nome exato, o nome sem distinguir maiusculas (se der em um so), e nulo pro que a ficha nao tem -- texto e lista nao sao campo simples",
				   CamposDaFicha.Ler(f, "BP") == $"BP = {NumFrm(f.BP)}" && CamposDaFicha.Ler(f, " bp ") == $"BP = {NumFrm(f.BP)}" && CamposDaFicha.Ler(f, "KeepsBody") == "KeepsBody = nao"
				   && CamposDaFicha.Ler(f, "naoexiste") == null && CamposDaFicha.Ler(f, "Class") == null, $"{CamposDaFicha.Ler(f, "BP")}; {CamposDaFicha.Ler(f, "KeepsBody")}");
		List<string> semCampo = [.. CamposDaFicha.DeBase.Where(c => CamposDaFicha.Ler(f, c.Nome)?.StartsWith(c.Nome + " = ", StringComparison.Ordinal) != true).Select(c => c.Nome)];
		List<string> editaveis = [.. CamposDaFicha.Editaveis], legiveis = [.. CamposDaFicha.Legiveis];
		AfirmarFrm("**TODO CAMPO DE BASE EXISTE NA FICHA, com esse nome exato**, e os de base vem na frente dos que o `/set` aceita",
				   semCampo.Count == 0 && editaveis.Take(CamposDaFicha.DeBase.Length).SequenceEqual(CamposDaFicha.DeBase.Select(c => c.Nome)), $"sem campo: {string.Join(", ", semCampo)}");
		(string Nome, double Min, double Max)[] gabaritoDeBase =
		[
			("BP", 1, 1e18), ("BPMod", 0.01, 1000), ("BPadd", 0, 1e18), ("hiddenpotential", 0, 1e18), ("UPMod", 0.01, 100),
			("physoff", 0.01, 1e6), ("physdef", 0.01, 1e6), ("technique", 0.01, 1e6), ("speed", 0.01, 1e6),
			("kioff", 0.01, 1e6), ("kidef", 0.01, 1e6), ("kiskill", 0.01, 1e6), ("magiskill", 0.01, 1e6),
			("baseKi", 1, 1e12), ("KiMod", 0.01, 1000), ("Ki", 0, 1e15), ("stamina", 0, 1e9), ("CurrentNutrition", 0, 1e6),
			("Idade", 0, 1000), ("GravMastered", 0, 1e6), ("techskill", 0, 100), ("ZeniBanco", 0, 1e15),
			("flightability", 0, 1e6), ("swimmastery", 0, 1e6), ("ResurrectedCount", 0, 1000), ("planetasDestruidos", 0, 1000),
			("KeepsBody", 0, 1),
			("maxstamina", 1, 1e9), ("staminagainMod", 0.01, 1000), ("satiationMod", 0.01, 1000),
		];
		List<(string Nome, double Min, double Max)> deBase = [.. CamposDaFicha.DeBase.Select(c => (c.Nome, c.Min, c.Max))];
		AfirmarFrm("(gabarito) A TABELA DOS CAMPOS DE BASE, linha por linha: os trinta campos, na ordem, cada um com a sua faixa", deBase.SequenceEqual(gabaritoDeBase),
				   $"{deBase.Count} linhas; fora do gabarito: {string.Join(", ", deBase.Except(gabaritoDeBase).Select(c => c.Nome))}; faltam: {string.Join(", ", gabaritoDeBase.Except(deBase).Select(c => c.Nome))}");
		AfirmarFrm("O QUE O `/set` ACEITA: nenhum travado (a vida, o caido, o morto, o zeni, o vilao...), nenhum que nao vai pro save, nenhum repetido -- e tudo o que ele aceita o `/get` le",
				   !editaveis.Any(n => Array.Exists(CamposDaFicha.Travados, t => string.Equals(t, n, StringComparison.OrdinalIgnoreCase))) && !editaveis.Contains("racialBp")
				   && editaveis.Distinct().Count() == editaveis.Count && editaveis.All(legiveis.Contains) && legiveis.Contains("HP") && legiveis.Contains("racialBp")
				   && CamposDaFicha.Travados.All(legiveis.Contains), $"{editaveis.Count} editaveis de {legiveis.Count} legiveis");

		System.Reflection.FieldInfo[] simples = [.. typeof(Fighter).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
			.Where(c => c.FieldType == typeof(double) || c.FieldType == typeof(int) || c.FieldType == typeof(long) || c.FieldType == typeof(bool))];
		List<string> soPelaCaixa = [.. simples.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => string.Join("/", g.Select(c => c.Name)))];
		AfirmarFrm("(guarda) NENHUM PAR DE CAMPOS SIMPLES DA FICHA SO DIFERE PELA CAIXA, e nenhum e so de leitura: o nome sem distinguir maiusculas acha um campo so, e o `/set` nao precisa perguntar se ele se escreve",
				   simples.Length == legiveis.Count && simples.Length > 300 && soPelaCaixa.Count == 0 && !simples.Any(c => c.IsInitOnly),
				   $"{simples.Length} campos simples; so pela caixa: {string.Join(", ", soPelaCaixa)}; so de leitura: {string.Join(", ", simples.Where(c => c.IsInitOnly).Select(c => c.Name))}");

		// ---------------------------------------------------------------- escrever
		string? motivo = CamposDaFicha.Por(f, " bp ", "5000", out string dito, out string nome);
		AfirmarFrm("ESCREVER UM CAMPO DE BASE: \"bp\" 5000 escreve o BP, diz de quanto pra quanto e devolve o nome como a ficha o escreve",
				   motivo == null && f.BP.Equals(5000d) && dito.StartsWith("BP: ", StringComparison.Ordinal) && dito.EndsWith(" -> 5000", StringComparison.Ordinal) && nome == "BP", $"{motivo}; {dito}; {nome}");
		string? baixo = CamposDaFicha.Por(f, "BP", "0", out _, out _), alto = CamposDaFicha.Por(f, "BP", "2e18", out _, out _), naBorda = CamposDaFicha.Por(f, "BP", "1", out _, out _);
		AfirmarFrm("**A FAIXA DO CAMPO DE BASE**: o BP nao desce de 1 nem passa de 1e18 (recusado, e nada muda); a borda vale",
				   baixo == "BP fica entre 1 e 1000000000000000000." && alto == baixo && naBorda == null && f.BP.Equals(1d), $"{baixo}; {alto}; {naBorda}; BP {f.BP}");
		double tetoDoVigor = f.maxstamina;
		AfirmarFrm("...E OS TRES CAMPOS DO VIGOR TEM PISO: com zero o teto do vigor ia a zero e o ganho de treino virava NaN pra sempre -- o teto nao desce de 1, e os dois multiplicadores, de 0.01",
				   CamposDaFicha.Por(f, "maxstamina", "0", out _, out _) == "maxstamina fica entre 1 e 1000000000." && CamposDaFicha.Por(f, "staminagainMod", "0", out _, out _) == "staminagainMod fica entre 0.01 e 1000."
				   && CamposDaFicha.Por(f, "satiationMod", "0", out _, out _) == "satiationMod fica entre 0.01 e 1000." && f.maxstamina.Equals(tetoDoVigor) && f.staminagainMod.Equals(1d) && f.satiationMod.Equals(1d),
				   $"maxstamina {f.maxstamina}; staminagainMod {f.staminagainMod}; satiationMod {f.satiationMod}");
		string? texto = CamposDaFicha.Por(f, "BP", "abc", out _, out _), nan = CamposDaFicha.Por(f, "BP", "NaN", out _, out _), infinito = CamposDaFicha.Por(f, "BP", "Infinity", out _, out _);
		AfirmarFrm("O QUE NAO E NUMERO E RECUSADO -- tambem o \"NaN\" e o \"Infinity\", que o leitor de numeros aceitaria", texto == "'abc' nao e numero." && nan == "'NaN' nao e numero."
				   && infinito == "'Infinity' nao e numero." && f.BP.Equals(1d), $"{texto}; {nan}; {infinito}");
		string? virgula = CamposDaFicha.Por(f, "BPMod", "2,5", out _, out _);
		AfirmarFrm("a virgula decimal vale: \"2,5\" e 2.5", virgula == null && f.BPMod.Equals(2.5), $"{virgula}; BPMod {f.BPMod}");
		const string PortaPropria = " nao se escreve por aqui: ele tem porta propria (um comando ou um verb) ou nao vai pro save.";
		double hp = f.HP, racial = f.racialBp;
		AfirmarFrm("**O TRAVADO E O QUE NAO VAI PRO SAVE NAO SE ESCREVEM**: a vida, o morto, o zeni do bolso e um multiplicador racial sao recusados, e nada muda",
				   CamposDaFicha.Por(f, "HP", "50", out _, out _) == "o campo HP" + PortaPropria && CamposDaFicha.Por(f, "dead", "sim", out _, out _) == "o campo dead" + PortaPropria
				   && CamposDaFicha.Por(f, "zeni", "9", out _, out _) == "o campo Zeni" + PortaPropria && CamposDaFicha.Por(f, "racialBp", "9", out _, out _) == "o campo racialBp" + PortaPropria
				   && f.HP.Equals(hp) && !f.dead && f.Zeni.Equals(0d) && f.racialBp.Equals(racial));
		string[] gabaritoDosTravados = ["HP", "dead", "KO", "aged_out", "IsInFight", "dashing", "isconcealed", "Zeni", "isVillain"];
		List<string> travadosQueEntram = [.. gabaritoDosTravados.Where(t => CamposDaFicha.Por(new Fighter(), t, "1", out _, out _) != $"o campo {t}{PortaPropria}")];
		AfirmarFrm("(gabarito) CADA TRAVADO PELO NOME: a vida, o morto, o caido, a velhice, a luta, a arrancada, o escondido, o zeni do bolso e o vilao sao recusados, um por um",
				   travadosQueEntram.Count == 0 && CamposDaFicha.Travados.Length == gabaritoDosTravados.Length,
				   $"entram: {string.Join(", ", travadosQueEntram)}; travados na lista: {CamposDaFicha.Travados.Length}");
		AfirmarFrm("o campo que a ficha nao tem e recusado pelo nome", CamposDaFicha.Por(f, "naoexiste", "1", out _, out _) == "a ficha nao tem o campo 'naoexiste'.");
		string? quebrado = CamposDaFicha.Por(f, "ResurrectedCount", "1.5", out _, out _), inteiro = CamposDaFicha.Por(f, "ResurrectedCount", "3", out string ditoInteiro, out _);
		AfirmarFrm("**O CAMPO INTEIRO RECUSA O NUMERO QUEBRADO** e aceita o inteiro", quebrado == "ResurrectedCount e numero inteiro (ate 2147483647)." && inteiro == null && f.ResurrectedCount == 3
				   && ditoInteiro == "ResurrectedCount: 0 -> 3", $"{quebrado}; {ditoInteiro}");
		string? grande = CamposDaFicha.Por(f, "golesDaAgua", "3000000000", out _, out _);
		AfirmarFrm("...E O QUE NAO CABE NO TIPO: 3 bilhoes num campo `int` e recusado", grande == "golesDaAgua e numero inteiro (ate 2147483647)." && f.golesDaAgua == 0, $"{grande}; golesDaAgua {f.golesDaAgua}");
		string? longo = CamposDaFicha.Por(f, "passe_do_enma_ate", "2000000000000", out _, out _), longoDemais = CamposDaFicha.Por(f, "passe_do_enma_ate", "1e16", out _, out _);
		AfirmarFrm("...e o campo `long` (um instante em milissegundos) aceita 2 trilhoes, e recusa o que passa de onde o numero ainda conta de um em um (9e15)",
				   longo == null && f.passe_do_enma_ate == 2_000_000_000_000L && longoDemais == "passe_do_enma_ate e numero inteiro (ate 9000000000000000).", $"{longo}; {f.passe_do_enma_ate}; {longoDemais}");
		string? sim = CamposDaFicha.Por(f, "KeepsBody", "SIM", out string ditoSim, out _);
		bool ligou = f.KeepsBody;
		List<string> palavrasErradas = [.. new[] { ("true", true), ("false", false), ("1", true), ("nao", false), ("TRUE", true), ("Nao", false), ("sim", true) }
			.Where(par => CamposDaFicha.Por(f, "KeepsBody", par.Item1, out _, out _) != null || f.KeepsBody != par.Item2).Select(par => par.Item1)];
		AfirmarFrm("...CADA PALAVRA DO SIM/NAO: true, 1 e sim ligam; false e nao desligam (sem distinguir maiusculas)", palavrasErradas.Count == 0, $"erradas: {string.Join(", ", palavrasErradas)}");
		string? zero = CamposDaFicha.Por(f, "KeepsBody", "0", out _, out _), talvez = CamposDaFicha.Por(f, "KeepsBody", "talvez", out _, out _);
		AfirmarFrm("O SIM/NAO aceita sim, nao, true, false, 1 e 0 (sem distinguir maiusculas) e recusa o resto", sim == null && ligou && ditoSim == "KeepsBody: nao -> sim" && zero == null
				   && !f.KeepsBody && talvez == "KeepsBody e sim ou nao.", $"{sim}; {ditoSim}; {zero}; {talvez}");
		string? naoDeBase = CamposDaFicha.Por(f, "wishedpoints", "7", out string ditoSolto, out _);
		AfirmarFrm("**O CAMPO QUE NAO E DE BASE E ESCRITO COM O AVISO** de que o jogo pode recalcular por cima -- e o de base sai sem o aviso",
				   naoDeBase == null && f.wishedpoints == 7 && ditoSolto == "wishedpoints: 0 -> 7 (este campo nao e de base: o jogo pode recalcular por cima)" && !ditoInteiro.Contains("nao e de base"), ditoSolto);

		// ---------------------------------------------------------------- os lugares
		List<string> semZona = [.. LugaresDoAdmin.Todos.Where(l => _catalogo?.Get(l) == null)];
		AfirmarFrm("**TODO LUGAR DO `/planet` EXISTE NO CATALOGO DE ZONAS**, e o nome digitado vira o canonico (\"earth\" e \"Earth\"; o que nao esta na lista e nulo)",
				   semZona.Count == 0 && LugaresDoAdmin.Achar("earth") == "Earth" && LugaresDoAdmin.Achar(" NAMEK ") == "Namek" && LugaresDoAdmin.Achar("Xyz") == null && LugaresDoAdmin.Achar("") == null,
				   $"sem zona no catalogo: {string.Join(", ", semZona)}");
		string[] gabaritoDosLugares =
		[
			"Earth", "Namek", "Vegeta", "Icer", "Arconia", "Arlia", "Makyo_Star", "Desert", "Hera", "Lookout", "Big_Geti_Star",
			"Small_Space_Station", "Large_Space_Station", "Afterlife", "Heaven", "Hell",
		];
		AfirmarFrm("(gabarito) OS LUGARES DO `/planet`, um por um e na ordem: os dezesseis", LugaresDoAdmin.Todos.SequenceEqual(gabaritoDosLugares),
				   $"fora do gabarito: {string.Join(", ", LugaresDoAdmin.Todos.Except(gabaritoDosLugares))}; faltam: {string.Join(", ", gabaritoDosLugares.Except(LugaresDoAdmin.Todos))}");

		// ---------------------------------------------------------------- os itens
		List<ItemDef> itens = [.. ItensDoAdmin.Todos];
		string aposentado = ItensAposentados.Todos.First(a => a.Id != "Staff").Id;
		string livro = LivroDeEnsinamentos.Prefixo + "Kamehameha|1";
		const string Esfera = "Esfera|0|1|acesa|comum", Pente = Jandirus.Core.Tech.BancadaDeCriacao.Pente;
		int ids = CatalogoDeItens.Todos.Count() + (CatalogoDeItens.Obras?.Todas.Count() ?? 0);
		AfirmarFrm("OS ITENS QUE O CHAT SUGERE: os das duas listas do catalogo (o Senzu entre eles), nenhum aposentado e nenhum de id com estado dentro",
				   itens.Count > 20 && itens.Exists(i => i.Id == "Senzu") && !itens.Any(i => i.Id.Contains('|'))
				   && !itens.Any(i => ItensAposentados.Todos.Any(a => a.Id != "Staff" && string.Equals(a.Id, i.Id, StringComparison.OrdinalIgnoreCase))), $"{itens.Count} itens");
		string? soObra = CatalogoDeItens.Obras?.Todas.Select(c => c.Id).FirstOrDefault(o => !CatalogoDeItens.Todos.Any(i => string.Equals(i.Id, o, StringComparison.OrdinalIgnoreCase)));
		AfirmarFrm("...E AS OBRAS ESTAO ENTRE OS SUGERIDOS: um id que so esta no catalogo de construcoes (e nao na tabela escrita a mao) esta la",
				   soObra != null && itens.Exists(i => string.Equals(i.Id, soObra, StringComparison.OrdinalIgnoreCase)), $"so das obras: {soObra}");
		AfirmarFrm("...CADA ID UMA VEZ: ha ids que estao nas duas listas, e eles saem uma vez so",
				   ids > itens.Count && itens.Select(i => i.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == itens.Count, $"{ids} ids nas duas listas, {itens.Count} itens sugeridos");
		AfirmarFrm("OS ITENS QUE SE DAO: o que o catalogo conhece, pelo id sem distinguir maiusculas -- tambem o que so se fabrica (o pente da bancada de criacao, que nao esta em lista nenhuma); o aposentado e o que nao existe, nao",
				   ItensDoAdmin.Achar(" senzu ")?.Id == "Senzu" && ItensDoAdmin.Achar(Pente) != null && !itens.Exists(i => i.Id == Pente) && ItensDoAdmin.Achar(livro) != null
				   && ItensDoAdmin.Achar(aposentado) == null && ItensDoAdmin.Achar("naoexiste") == null, $"pente: {ItensDoAdmin.Achar(Pente)?.Id}; aposentado testado: {aposentado}");
		AfirmarFrm("**...MENOS A ESFERA DO DRAGAO**: o catalogo monta a ficha dela pelo id (o slot da mochila e desenhado assim), e ela NAO se da -- mora no set, e na mochila seria uma pilha falsa",
				   CatalogoDeItens.Get(Esfera) != null && ItensDoAdmin.Achar(Esfera) == null, $"o catalogo monta '{Esfera}': {CatalogoDeItens.Get(Esfera) != null}");
	}
}
