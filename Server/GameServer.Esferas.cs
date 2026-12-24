using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Jandirus.Core.Magic;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// UM SET DE ESFERAS -- a `obj/DragonStatue` do DM com as sete penduradas nela (`Dragonballs.dm:27`).
///
/// ============================ A ESTATUA E O SET, E NAO UM MOVEL ============================
/// No DM tudo o que importa (quantos desejos, que poder, que planeta, quando volta, quem criou) mora
/// na ESTATUA, e cada esfera COPIA esses campos a cada tique (`Tick`, :295-301) porque no BYOND nao
/// havia outro jeito de um objeto perguntar ao outro. Aqui a copia nao existe: as esferas apontam pro
/// set pelo <see cref="Id"/> e leem dele. O que o DM chama de "re-sincronizar" (o bloco :191-205 do
/// `D_Wish`) e simplesmente ler este objeto.
///
/// O `WishCount` E DO SET, e nao de cada esfera. **Este e o furo mais grave do original** e ele foi
/// medido na Fase 0: com o contador por ESFERA, sete jogadores clicando as sete esferas diferentes
/// tiram `Wishs x 7` desejos de uma ativacao -- vinte e um no Porunga de Namek. Aqui ha um contador,
/// no set, e uma trava, no set.
/// ========================================================================================
/// </summary>
public sealed class SetDeEsferas
{
	/// <summary>`BallID`, 1..999 nos sets de jogador e 0 no eterno. Ver <see cref="Esferas.SetDeJogador"/>.</summary>
	public int Id;

	/// <summary>Este e o Porunga de Namek -- o `obj/DragonStatue/Eternal` (:376).</summary>
	public bool Eterno;

	/// <summary>
	/// ONDE O SET VIVE -- as TRES partes da <see cref="ZoneKey"/>, e nao o nome.
	///
	/// Mesma escolha (e mesmo motivo) da <see cref="Obra.ZonaTipo"/>: o nome nao e endereco, dois
	/// mundos gerados homonimos existem, e uma estatua erguida num sorteado voltaria do disco numa
	/// zona pre-feita que nao existe. Ver o cabecalho de la -- este repo ja pagou por isso uma vez.
	/// </summary>
	public byte ZonaTipo;
	public string ZonaNome = "";
	public ulong ZonaSeed;

	[JsonIgnore] public ZoneKey Zona => new(ZonaTipo, ZonaNome, ZonaSeed);

	public void PorZona(ZoneKey z) { ZonaTipo = z.Kind; ZonaNome = z.Name; ZonaSeed = z.Seed; }

	/// <summary>Onde a estatua esta fincada, em pixels da zona.</summary>
	public float Ex, Ey;

	/// <summary>
	/// QUEM ERGUEU -- assinatura (o personagem), conta (a pessoa) e o nome que a tela le.
	///
	/// A ASSINATURA E A QUE MANDA, e e a mesma disciplina do <see cref="Dominio.Assinatura"/>: o set e
	/// de um PERSONAGEM. O DM guarda `CreatorSig` na estatua exatamente por isso (:164-169), e e a
	/// metade do bloqueio do criador que sobrevive ao relog -- a outra metade dele e um `mob` `tmp`
	/// que morre no reboot.
	/// </summary>
	public string CriadorSig = "", CriadorConta = "", CriadorNome = "";

	/// <summary>`WishPower` -- o BP do criador NA HORA (namekian.dm:97). Nunca se atualiza sozinho.</summary>
	public double Poder;

	/// <summary>`Wishs`, 1..3. Estatua de jogador nasce com 1; o eterno tem 3 (define).</summary>
	public int Desejos = 1;

	/// <summary>`OffTime` em `Year` do DM. Ver <see cref="Esferas.SegundosDe"/>.</summary>
	public double OffTime = Esferas.OffTimeDeJogador;

	/// <summary>Quando as sete voltam a valer, em segundos do <see cref="GameServer.TempoDoMundo"/>.</summary>
	public double AtivoEm;

	/// <summary>
	/// **QUANTAS VEZES ESTE SET JA SE ESPALHOU.** Conta espalhadas. Nao e mais o endereco das celulas.
	/// </summary>
	public int Ciclo;

	/// <summary>
	/// O SAL DESTA ESPALHADA, 16 hex. O dono (2026-10-21): cada uso sorteia um sal de verdade, guardado
	/// aqui e no <c>esferas.json</c>. O mesmo sal cai nas mesmas vagas do habitat; um sal novo, nao.
	/// Largura fixa pra o retrato da limpeza, que compara o tamanho do arquivo.
	/// </summary>
	public string SalHex = "0000000000000000";

	public ulong LerSal() =>
		ulong.TryParse(SalHex, System.Globalization.NumberStyles.HexNumber,
			System.Globalization.CultureInfo.InvariantCulture, out ulong v) ? v : 0UL;

	public void GravarSal(ulong sal) =>
		SalHex = sal.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);

	/// <summary>`WishCount` -- quantos desejos ja saíram desta ativacao. Do SET, ver o cabecalho.</summary>
	public int Pedidos;

	/// <summary>`CompletelyInert` (:172): o set morreu. So o criador vivo o levanta (`Revive_Set`).</summary>
	public bool Inerte;

	/// <summary>
	/// **O ULTIMO TIQUE VIU ESTE SET ACORDADO** -- o `IsInactive` do DM (`Dragonballs.dm:166`), ao contrario, e
	/// pra uma coisa so: achar a VIRADA de apagado pra acordado, que e o instante em que quem esta no planeta
	/// precisa de um `S2C.Esferas` novo. Quem escreve e quem le e o item 1 do `TickDasEsferas`, e mais ninguem.
	///
	/// NAO VAI PRO DISCO, pela conta do <see cref="Esfera.Portador"/>: e estado de SESSAO. O que ele separa e
	/// "as telas ligadas agora ja receberam este set aceso" de "ainda nao", e depois de um reinicio nao ha tela
	/// que tenha recebido nada. Falso de nascenca serve aos dois casos: o set recem-erguido esta apagado mesmo, e
	/// o que volta do disco ja acordado custa UM pacote no primeiro tique -- pra uma zona que no boot esta vazia.
	/// </summary>
	[JsonIgnore] public bool VistoAcordado;

	/// <summary>
	/// **O DESEJO SUPREMO FOI GRAVADO NESTAS ESFERAS** -- `HasStrongestWish` (`Dragonballs.dm:44`).
	///
	/// Comprado na CRIACAO da estatua por `SW_WISH_PRICE` = 2.000.000 zeni (`namekian.dm:101-109`), e
	/// so entao "Strongest in the Universe" entra no menu (`WishTable.dm:147-148`). E o unico desejo do
	/// Shenron que **nao** sai da escada de poder: ele sai do bolso de quem ergueu.
	///
	/// PERSISTE NA ESTATUA e nao na esfera, como no DM: as sete se refazem a cada ciclo e levariam o
	/// campo pro lixo junto.
	/// </summary>
	public bool TemSupremo;

	/// <summary>`dragonname` e `title` (:45-47). O eterno nasce com os dele (:386-387).</summary>
	public string NomeDoDragao = "SHENLONG", TituloDoDragao = "O DRAGÃO ETERNO";

	/// <summary>
	/// O SIMBOLO da folha do dragao -- "shenron" ou "porunga". **Simbolo, e nao `res://`**.
	///
	/// Regra da casa §0.1: quem traduz simbolo em caminho e o cliente (`EsferaDesenhada.FolhaDe`).
	/// O `MandarObras` manda `res://` porque o caminho vem do JSON do catalogo, que e DADO; aqui nao
	/// ha catalogo, e cravar `res://` no servidor seria o servidor conhecendo o Godot por dentro.
	/// </summary>
	public string Dragao = "shenron";

	/// <summary>A folha da ESFERA: "comum" (`Dragonballs.dmi`) ou "namek" (`dragonball.dmi`).</summary>
	public string Folha = "comum";

	/// <summary>
	/// (2026-10-22) OS DESEJOS QUE O CRIADOR TIROU DESTE DRAGAO -- o menu da estatua (`ConfigDaEstatua`, "liga e desliga, sem troca"). Ids
	/// de `Desejos.Todos`. O dragao nao os oferece (`GameServer.MenuDaqui`), e o pedido por verbo cai na mesma recusa. Vai pro disco.
	/// </summary>
	public List<string> Desligados = [];

	/// <summary>
	/// (2026-10-31, o pedido 195) AS ESFERAS POR JOGADOR: o id do set do servidor de que este e a COPIA de um jogador e a assinatura de quem
	/// a tem. Ver `GameServer.EsferasPorJogador.cs`. Vao pro disco: o que ele juntou continua juntado.
	/// (2026-12-06, o pedido 302) QUEM DIZ QUE O SET E COPIA E O `SoDe` (vazio = o set e do servidor), e nao o `Base`: a copia do Porunga, o
	/// set eterno de id 0, tem `Base == 0`.
	/// </summary>
	public int Base;
	public string SoDe = "";

	/// <summary>Pro log: "#12 em Earth".</summary>
	[JsonIgnore] public string Etiqueta => $"#{Id} em {ZonaNome}";
}

/// <summary>UMA DAS SETE. O `obj/DB` (`Dragonballs.dm:152`).</summary>
public sealed class Esfera
{
	/// <summary>De que set ela e -- o `BallID`. E a unica ligacao; o resto ela le do set.</summary>
	public int Set;

	/// <summary>1..7. E o `icon_state` quando ativa, e e o leque de pixels quando varias empilham.</summary>
	public int Numero;

	/// <summary>Em que zona ela esta AGORA. Pode nao ser a do set: quem a carregou pra fora a tirou dali.</summary>
	public byte ZonaTipo;
	public string ZonaNome = "";
	public ulong ZonaSeed;

	[JsonIgnore] public ZoneKey Zona => new(ZonaTipo, ZonaNome, ZonaSeed);

	public void PorZona(ZoneKey z) { ZonaTipo = z.Kind; ZonaNome = z.Name; ZonaSeed = z.Seed; }

	[System.Text.Json.Serialization.JsonConverter(typeof(CoordenadaFixa))]
	public float X, Y;

	/// <summary>
	/// QUEM A CARREGA -- o `container` do DM (:167). Zero = no chao.
	///
	/// E o ID de sessao, e por isso ele **nao vai pro disco**: id se reusa, e uma esfera que voltasse
	/// do save "carregada pelo jogador 7" seria dada a quem entrasse com aquele numero. No DM o mesmo
	/// caso e resolvido no `Logout` (que espalha, :217) e no filtro do save (que exige `x>=1`, ou seja
	/// **esfera em inventario nunca era salva**) -- as duas metades dizendo "esfera sempre volta pro
	/// chao". Aqui uma linha diz isso: o portador nao persiste.
	///
	/// (2026-10-19) A ESFERA NA MAO APARECE NA MOCHILA (dono), e este campo continua sendo a unica resposta: a mochila so a
	/// MOSTRA, pelo pacote -- ver `Jandirus.Core.Magic.EsferaNaMochila` e `GameServer.EsferasNaMochila.cs`.
	/// </summary>
	[JsonIgnore] public int Portador;

	/// <summary>
	/// ELA CAIU NUM LUGAR SEM MAPA e precisa ser assentada quando houver um.
	///
	/// Um planeta gerado so tem colisao enquanto alguem esta nele. O espalhamento e funcao pura e
	/// acontece de qualquer jeito (senao um set num mundo vazio nao teria posicao nenhuma); o encaixe
	/// numa celula LIVRE precisa do mapa. Este bit e o bilhete: o tique reassenta quando a zona nascer.
	///
	/// ============================ ELE **VAI PRO DISCO**, E A PRIMEIRA VERSAO NAO IA ============================
	/// Ele nasceu `[JsonIgnore]`, e a carga ligava o bilhete em TODAS as esferas "porque o mapa pode ter
	/// mudado de forma". Duas coisas erradas numa linha:
	///
	///   * **o mapa nao muda de forma** -- ele e funcao pura da seed (regra 0.2). A justificativa era
	///     falsa;
	///   * e o efeito era grave: no primeiro tique depois de um reinicio, TODA esfera voltava pra
	///     posicao da semente. Quem tivesse juntado cinco num monte antes de deslogar as encontraria
	///     espalhadas de novo -- e o X/Y no arquivo, que existe justamente pra guardar onde a MAO do
	///     jogador as deixou, nao valeria nada.
	///
	/// Persistido, ele diz o que sempre quis dizer: *"esta aqui NAO foi encaixada ainda"*. Quem foi
	/// encaixada fica onde esta, e quem nasceu num mundo vazio e encaixada no dia em que alguem pisar la.
	/// ========================================================================================================
	/// </summary>
	public bool PrecisaAssentar;
}

/// <summary>
/// **AS ESFERAS DO DRAGAO EM JOGO** -- o set, o espalhamento, o radar, a invocacao e o dragao.
///
/// Porte de `Code/Modules/Magic/Dragonballs.dm`. A TABELA DE DESEJOS e a Fase 2 e mora noutro lugar:
/// aqui termina em <see cref="AbrirOsDesejos"/>, que e o ponto de plugue e esta documentado como tal.
///
/// ============================ TRES FUROS DO ORIGINAL FORAM FECHADOS, E ESTAO NOMEADOS ============================
///   1. **`Create_Dragon_Statue` nao chamava `RecreateBalls()`** (namekian.dm:75-109). Uma estatua
///      recem-erguida ficava SEM esferas ate o criador usar `Redo()`. Isso e um buraco, e nao um
///      desenho: o proprio `Redo` cria as sete. Aqui erguer a estatua cria as sete.
///   2. **A trava de invocacao era por ESFERA** (`obj/var/tmp/summoned`, :2), entao sete pessoas
///      clicando as sete esferas abriam sete listas de desejos da mesma ativacao. Aqui a trava e do
///      SET, que e o que o DM sempre quis dizer.
///   3. **`Ballplanet` nulo fazia `Scatter()` a cada 10 s pra sempre** (:323-329, `"Earth" != null`).
///      Aqui a policia compara ZONA com ZONA e um set sem zona nao existe -- ele nao chega a nascer.
///
/// ============================ E UMA REGRA QUE O DM NAO TEM: O MUNDO ACABA, O SET ACABA ============================
/// No original um planeta destruido nao mexe uma linha nas esferas -- e neste port isso durou ate a
/// medicao mostrar o que significava: o Porunga ancorado em Namek continuava **vivo** dentro de um
/// planeta que recusa pouso, com o zelador recriando as sete de segundo em segundo, pra sempre.
///
/// O dono decidiu: *"sim porunga morre em namek quando namek explode, so voltando quando o planeta e
/// restaurado pelas esferas de outro lugar"*. A regra inteira mora em
/// <see cref="EnterrarSetsDeMundosMortos"/>, e a volta em <see cref="ErguerOSetEterno"/> -- e nada
/// novo foi para o disco por causa dela: "o Porunga esta morto" e `planetas-mortos.json` mais a
/// ausencia dele em `_sets`.
/// ================================================================================================================
///
/// O que NAO foi "consertado" de proposito: `Destroy_Statue` e `Destroy_Ball` continuam abertos a
/// QUALQUER UM (o proprio `desc` da estatua promete isso, :30), e o dragao continua matavel por quem
/// tiver `expressedBP >= WishPower`. Sao decisoes do original, e ruidosas -- mudar era design novo.
/// ============================================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Os sets vivos. Lista e nao dicionario: sao poucos, e a busca e por id E por zona.</summary>
	private readonly List<SetDeEsferas> _sets = [];

	/// <summary>As esferas soltas no mundo -- sete por set.</summary>
	private readonly List<Esfera> _esferas = [];

	/// <summary>
	/// O DRAGAO DE PE, por set: quem invocou e ate quando ele fica.
	///
	/// Dicionario e nao campo do set: ele e transiente (morre no reboot, como o `DragonObject` do DM
	/// que nem `SaveItem` tinha) e gravar no set poria estado de sessao dentro do arquivo do mundo.
	/// </summary>
	private readonly Dictionary<int, Invocacao> _invocacoes = [];

	/// <summary>Uma invocacao em pe -- o `DragonObject` (:5) mais o `usr.summoning` (:1).</summary>
	public sealed class Invocacao
	{
		public int Set;
		public int Invocador;
		public Vec2 Onde;

		/// <summary>Segundos do <see cref="TempoDoMundo"/> em que o dragao vai embora sozinho.</summary>
		public double ExpiraEm;
	}

	/// <summary>
	/// QUANTO TEMPO O DRAGAO ESPERA por um pedido antes de ir embora.
	///
	/// **NAO EXISTE NO DM**, e nao podia existir: la o `D_Wish` e um proc que BLOQUEIA dentro de um
	/// `input()` modal, entao o dragao vive exatamente enquanto a caixa de dialogo estiver aberta.
	/// Aqui nao ha modal (mesma escolha que a conquista ja fez: *"o que era caixa de dialogo virou
	/// ARGUMENTO"*), e sem um prazo um dragao invocado por quem fechou o jogo ficaria de pe pra
	/// sempre, trancando o set.
	/// </summary>
	private const double SegundosDoDragaoDePe = 120;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--menudodragaoteste`): o pedido concedido nao devolve a espera do dragao -- o
	/// prazo conta so da invocacao, e o set de tres pedidos tem os mesmos 120 s do de um. Falso em jogo, sempre.
	/// </summary>
	public static bool DragaoNaoRenovaAEsperaDeTeste;

	/// <summary>O que as esferas disseram -- ligada so pela bancada, como a `EscutaDaConquista`.</summary>
	internal static List<string>? EscutaDasEsferas;

	/// <summary>
	/// O `S2C.Esferas` QUE SAIU, por destinatario: pra quem (o id) e o fio. Nulo fora da bancada -- o mesmo molde
	/// do `EscutaDeBlocos`. Ver a linha de escuta no <see cref="MandarEsferas"/>.
	///
	/// A <see cref="EscutaDasEsferas"/> de cima guarda o que o sistema DISSE ao mundo; esta guarda o que a TELA de
	/// cada um recebeu, e e so isso que decide se a esfera se desenha apagada ou acesa (`EsferaDesenhada`). O
	/// "acordado" do servidor e conta de relogio (<see cref="SetAtivo"/>) e muda sem ninguem mandar nada: um set
	/// pode estar acordado no `db_ver` e apagado na tela, e so o fio mostra a diferenca.
	///
	/// OS BYTES E NAO OS CAMPOS, pelo motivo da `EscutaDeDecalques`: campo copiado repetiria a decisao de quem
	/// escreveu, e os dois concordariam por construcao.
	/// </summary>
	internal static List<(int Para, byte[] Fio)>? EscutaDoFioDasEsferas;

	private string CaminhoDasEsferas =>
		System.IO.Path.Combine(_store?.Pasta ?? ".", "esferas.json");

	// =====================================================================
	// DISCO
	// =====================================================================
	private sealed class LivroDasEsferas
	{
		public List<SetDeEsferas> Sets = [];
		public List<Esfera> Esferas = [];

		/// <summary>(2026-10-31, o pedido 195) O modo das esferas por jogador -- a chave do admin. Ver `GameServer.EsferasPorJogador.cs`.</summary>
		public bool PorJogador;
	}

	/// <summary>
	/// O ESFERAS.JSON COMO ESTA NO DISCO (quem chama confere que ele existe), ja CURADO: (2026-12-07, o pedido 307) os ids aposentados
	/// (`ConfigDaEstatua.Aposentados`, o "corpo_saiyajin") saem do `Desligados` de cada set -- e das copias por jogador, que o herdam e nao
	/// se refazem. Sem isso o set gravado antes continuaria citando o desejo na linha "desligados por quem ergueu" (`VerAsEsferas`). O
	/// proximo `SalvarEsferas` ja regrava sem ele. A `--desejoteste` le o disco por aqui.
	/// </summary>
	private LivroDasEsferas? LerOLivroDasEsferas()
	{
		LivroDasEsferas? l = JsonSerializer.Deserialize<LivroDasEsferas>(
			System.IO.File.ReadAllText(CaminhoDasEsferas),
			new JsonSerializerOptions { IncludeFields = true });
		foreach (SetDeEsferas s in l?.Sets ?? []) s.Desligados.RemoveAll(ConfigDaEstatua.Aposentados.Contains);
		return l;
	}

	private void CarregarEsferas()
	{
		// ============================ ESVAZIA ANTES DE LER, E ISSO NAO E ZELO -- E OBRIGACAO ============================
		// Ele nasceu enchendo (`AddRange`) porque so rodava uma vez, no boot, com as listas vazias. Isso
		// deixou de ser verdade quando este sistema se inscreveu na LIMPEZA TOTAL: o `Zerar` das esferas
		// re-ergue o Porunga de Namek NA MEMORIA, e a bancada `--wipeteste` recarrega o mundo do disco
		// logo depois. Sem estas duas linhas, o eterno da memoria e o eterno do arquivo virariam DOIS
		// sets com o mesmo `Id = 0` -- e `RefazerAsEsferas` apagaria as sete de um pelo id do outro.
		//
		// E a mesma familia que o cabecalho da bancada ja nomeia (`mundo`, `naves`, `conquista`,
		// `reputacao`): carregadores que *"so sao reexecutaveis porque o `Zerar()` acabou de esvaziar
		// tudo"*. A diferenca e que aqui o `Zerar` **nao** deixa vazio de proposito -- ele deixa o set
		// eterno de pe --, entao a dependencia nao daria pra honrar de fora. Ela se resolve aqui.
		// ==========================================================================================================
		_sets.Clear();
		_esferas.Clear();

		try
		{
			if (System.IO.File.Exists(CaminhoDasEsferas))
			{
				LivroDasEsferas? l = LerOLivroDasEsferas();

				if (l != null) { _sets.AddRange(l.Sets); _esferas.AddRange(l.Esferas); _esferasPorJogador = l.PorJogador; }
			}
		}
		catch (Exception e) { GD.PushWarning($"[server] esferas.json ilegivel: {e.Message}"); }

		// ============================ SET ORFAO SOME, ALTO ============================
		// Mesma disciplina do `CarregarConquista`: um set num mundo gerado que nao existe nesta seed
		// de universo nao pode virar "estatua de um planeta que nao existe". E a esfera sem set e a
		// que o DM DELETA no `Tick` quando `HomeStatue` e nulo (:293-294) -- aqui ela some na carga,
		// que e dez segundos mais cedo e uma varredura a menos.
		// ==========================================================================
		// O ID TAMBEM E CONFERIDO, e nao so a zona: `Esferas.SetDeJogador` diz o que e um `BallID`
		// valido (1..999), e o zero e reservado ao eterno. Um save com id fora da faixa faria dois sets
		// disputarem a mesma faixa de ids de tela (`set*10 + n`, ver `MandarEsferas`) -- e o cliente
		// desenharia um por cima do outro, calado.
		// (2026-10-31, o pedido 195) ...e a COPIA de um jogador (ids de `PrimeiroIdDeCopia` pra cima) vale enquanto o set de que ela e copia
		// existir -- a copia orfa cai aqui junto.
		int setsOrfaos = _sets.RemoveAll(
			s => s.ZonaNome.Length == 0 || (EhCopia(s) ? s.Id < PrimeiroIdDeCopia : !s.Eterno && !Esferas.SetDeJogador(s.Id)));
		// (2026-12-06, o pedido 302) A CURA DO ARQUIVO GRAVADO ANTES DO CONSERTO: a copia do Porunga nascia com cara de set do servidor e
		// ganhava copias dela mesma, que eram as que cada jogador via. A espera e os pedidos gastos numa copia de copia passam pra copia
		// que fica (a do mesmo dono, no mesmo planeta) -- quem ja pediu nao ganha os pedidos de volta --, e ela cai com as orfas. Com o
		// modo desligado nenhuma copia volta do disco.
		foreach (SetDeEsferas deCopia in _sets.Where(t => EhCopia(t) && _sets.Exists(b => b.Id == t.Base && EhCopia(b))))
			if (_sets.Find(f => BaseDe(f) != null && f.Zona.Hash == deCopia.Zona.Hash && f.SoDe == deCopia.SoDe) is { } fica)
				(fica.AtivoEm, fica.Pedidos) = (Math.Max(fica.AtivoEm, deCopia.AtivoEm), Math.Max(fica.Pedidos, deCopia.Pedidos));
		setsOrfaos += _sets.RemoveAll(CopiaSemLugar);
		int esferasOrfas = _esferas.RemoveAll(e => !_sets.Any(s => s.Id == e.Set));
		if (setsOrfaos > 0 || esferasOrfas > 0)
			GD.PushWarning($"[server] esferas: {setsOrfaos} set(s) e {esferasOrfas} esfera(s) sem dona -- descartados");

		// (2026-10-21) O DRAGAO DA TERRA SE CHAMA SHENLONG (dono): o set da Terra salvo antes nasceu "SHENRON", e muda de nome na carga.
		foreach (SetDeEsferas s in _sets)
			if (!s.Eterno && s.NomeDoDragao == "SHENRON" && string.Equals(s.ZonaNome, "Earth", StringComparison.OrdinalIgnoreCase))
				s.NomeDoDragao = Esferas.NomeDoShenlong;

		GD.Print($"[server] esferas: {_sets.Count} set(s), {_esferas.Count} esfera(s)"
			   + (_sets.Count > 0 ? " -- " + string.Join(", ", _sets.Select(s => s.Etiqueta)) : ""));

		// A DIVIDA SAI NO BOOT, como a da conquista e a da reputacao. Ver o porque la.
		GD.Print($"[server] esferas: faltam {Esferas.OqueFalta.Length} -- "
			   + string.Join("; ", Esferas.OqueFalta));

		// ============================ E SET DE MUNDO MORTO NAO VOLTA DO DISCO ============================
		// A TERCEIRA porta do mesmo funil (as outras duas: o commit da destruicao e o tique). Ela vem
		// **antes** do `ErguerOSetEterno` porque um set eterno lido do arquivo faria aquele metodo sair
		// na primeira linha dele (`_sets.Any(s => s.Eterno)`) -- ou seja, o portao de planeta morto que
		// ele carrega nem seria consultado, e o Porunga voltaria a existir num cadaver **so por reiniciar
		// o servidor**.
		//
		// Um arquivo assim nao nasce sozinho num servidor que rodou com esta regra (a morte grava a
		// ausencia na hora), e e por isso mesmo que ele PRECISA ser tratado aqui: quando ele aparecer vai
		// ser por um backup restaurado, uma gravacao perdida ou um `planetas-mortos.json` mexido a mao --
		// e nenhuma das tres avisa. A ordem do boot ja garante a resposta: `CarregarPlanetasMortos` roda
		// bem antes daqui (ver `GameServer.cs`).
		// ============================================================================================
		EnterrarSetsDeMundosMortos();

		ErguerOSetEterno();
		SalvarEsferas();
		CarregarNegras();
	}

	/// <summary>
	/// ============================ O PORTAO DA LIMPEZA VALE AQUI TAMBEM, E ELE E O QUE IMPEDE UM ACIDENTE ============================
	/// `_limpezaEmCurso` nao e enfeite de `Persistir`: o `Zerar` deste sistema **re-ergue o set eterno**,
	/// e erguer passa por `EspalharOSet`, que chama este metodo. Sem o portao, o passo 3 da limpeza
	/// gravaria um `esferas.json` com SO o Porunga dentro -- e o passo 4 o apagaria em seguida, que ainda
	/// seria inofensivo.
	///
	/// O que **nao** e inofensivo e a outra passagem: a `--wipeteste` chama o `Zerar` de todos os
	/// inscritos com o `_store` ja apontando pra pasta DE VERDADE do dono (o `finally` do `NaCaixa`, que
	/// devolve a pasta ANTES de zerar a memoria). Sem esta linha, essa passada grava o arquivo de um
	/// mundo recem-nascido por cima das estatuas do dono -- a bancada apagaria justamente o mundo que
	/// veio medir. E o mesmo acidente que custou o `saves/planetas-mortos.json` uma vez neste projeto.
	///
	/// E nao ha nada a recuperar depois: com a memoria de fato zerada, o arquivo volta certo na proxima
	/// gravacao -- que e o PRIMEIRO TIQUE: o Porunga re-erguido nasce com a espera de nascimento, e o
	/// zelador grava o corte que faz nela (ver <see cref="ManterOSetEterno"/>). E ela nao pode demorar: um
	/// servidor que reinicie sem o arquivo ergue OUTRO Porunga, com a espera contada do reinicio e nao da
	/// limpeza (a `--wipeteste`, secao 13, mede as duas metades).
	/// ================================================================================================================================
	/// </summary>
	private void SalvarEsferas()
	{
		if (_store == null || _limpezaEmCurso) return;
		try
		{
			var l = new LivroDasEsferas { Sets = _sets, Esferas = _esferas, PorJogador = _esferasPorJogador };
			string tmp = CaminhoDasEsferas + ".tmp";
			System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(l,
				new JsonSerializerOptions { IncludeFields = true, WriteIndented = true }));
			System.IO.File.Move(tmp, CaminhoDasEsferas, overwrite: true);
		}
		catch (Exception e) { GD.PushWarning($"[server] nao deu pra salvar esferas.json: {e.Message}"); }
	}

	// =====================================================================
	// A LIMPEZA TOTAL
	// =====================================================================
	/// <summary>
	/// **AS ESFERAS DE JOGADOR SOMEM.** O `Zerar` deste sistema na LIMPEZA TOTAL -- ver o cabecalho de
	/// `GameServer.Limpeza.cs`.
	///
	/// ============================ AS TRES LISTAS SAO O SISTEMA INTEIRO, E ELAS CAEM JUNTAS ============================
	/// O pedido do dono foi literal -- *"inscreve as esferas pra o wipe limpar elas tb, principalmente as
	/// esferas criadas por jogadores"* --, e "as esferas criadas por jogadores" nao e uma coisa so. Sao
	/// tres, e as tres estao aqui porque as tres moram neste arquivo:
	///
	///   * <see cref="_sets"/> -- A ESTATUA. Ela carrega o vinculo com o dono (`CriadorSig`,
	///     `CriadorConta`, `CriadorNome`), o `TemSupremo` que custou 2.000.000 de zeni, o `Ciclo` (que e
	///     o ENDERECO das sete), o `Pedidos`, o `Inerte` e o `Poder` do criador. Some o objeto, some tudo
	///     isso junto -- nao ha uma segunda copia em lugar nenhum.
	///   * <see cref="_esferas"/> -- AS SETE. As do chao e **as que estao na mao de alguem**: nao ha
	///     mochila nenhuma no caminho, o "carregar" e o campo <see cref="Esfera.Portador"/> DENTRO deste
	///     mesmo objeto (ver o cabecalho dele). Limpar a lista tira as duas de uma vez.
	///   * <see cref="_invocacoes"/> -- O DRAGAO DE PE. Dicionario indexado por id de SESSAO: sobrevivendo,
	///     ele tranca o set (`_invocacoes.ContainsKey`) e entrega o dragao de um estranho ao proximo
	///     jogador que receber aquele id.
	///
	/// E O CONTADOR DE ID CAI JUNTO SEM PRECISAR DE LINHA, porque nunca houve contador: `ProximoIdDeSet`
	/// varre `_sets` atras do primeiro livre. Com a lista vazia, o mundo novo volta a ter os 999 `BallID`
	/// -- e nenhum id de tela (`set*10 + n`) herdado.
	/// ============================================================================================================
	///
	/// ============================ O QUE E DAS ESFERAS E **NAO** MORA AQUI (e quem leva) ============================
	/// Nada disto fica orfao, e nenhum destes sistemas precisou de linha nova -- so de conferencia:
	///
	///   * A ESTATUA **NAO** E UMA <see cref="Obra"/>. Ela nunca entra em `_noChao`, entao a limpeza das
	///     construcoes nao a via -- e era exatamente por isso que ela sobrevivia inteira.
	///   * O DRAGON RADAR e um item de mochila, e a mochila mora dentro do save do personagem
	///     (`CharacterSave`). Ele morre com a conta, que e o primeiro inscrito da lista.
	///   * A DIVIDA DO DESEJO SUPREMO (`Ficha.sw_doom_year`) e a LINGUA DOS DEUSES (`Ficha.godtongue`)
	///     tambem sao campos da Ficha -- mesmo caminho, mesma conta, mesma morte.
	///   * O DINHEIRO do supremo ja foi gasto; o que a limpeza apaga e a estatua que ficou com ele.
	/// ==========================================================================================================
	///
	/// **O SET ETERNO NAO E APAGADO AQUI, E ELE TAMBEM NAO SOBREVIVE**: ele e RECRIADO, e a recriacao e
	/// uma passada DEPOIS de todos os `Zerar` (ver <see cref="RemontarOMundoNovo"/>). O porque, e por que
	/// ela nao pode acontecer dentro desta funcao, esta escrito la.
	/// </summary>
	private void ZerarEsferas()
	{
		_sets.Clear();
		_esferas.Clear();
		_invocacoes.Clear();

		// QUEM OLHAVA UM DRAGAO deixa de olhar: a lista e por id de SESSAO, como a das invocacoes, e pelo mesmo
		// motivo nao pode atravessar a limpeza.
		_olhandoODragao.Clear();
	}

	// =====================================================================
	// O SET ETERNO -- `Build_Eternal_Dragonballs()` (:432-453)
	// =====================================================================
	/// <summary>
	/// AS ESFERAS DE NAMEK, que existem SEM jogador nenhum.
	///
	/// ============================ POR QUE ELAS PRECISAM EXISTIR ============================
	/// O cabecalho do bloco no DM (:360-368) explica melhor do que eu explicaria: *"nunca existia um
	/// set no mundo (esferas so nasciam se um deus criasse uma DragonStatue) -- por isso 'elas nunca
	/// aconteciam'"*. Sem este set, o sistema inteiro depende de um Namekuseijin do Cla do Dragao
	/// existir, ter marcos pra gastar e dominar um planeta.
	/// =================================================================================
	///
	/// NAMEK E PRE-FEITA NESTE PORT, entao a checagem do DM (varrer areas atras de `A.Planet ==
	/// "Namek"`, e remarcar pra 600 s se nao houver) vira uma pergunta ao catalogo: a zona existe? Se
	/// nao existir -- um manifesto de mapas mutilado --, o set nao nasce e o log diz por que. **Nunca
	/// no planeta errado**, que era a regra inteira daquele bloco.
	///
	/// ============================ E **NUNCA NUM PLANETA QUE NAO EXISTE MAIS** ============================
	/// Esta e a metade que faltava pro pedido do dono (*"porunga morre em namek quando namek explode,
	/// so voltando quando o planeta e restaurado"*), e ela mora AQUI porque este e o unico lugar do jogo
	/// que faz um set eterno nascer -- boot (`CarregarEsferas`), limpeza total (`RemontarOMundoNovo`) e
	/// a restauracao do planeta (`RessuscitarPlaneta`). Sem esta pergunta, o
	/// <see cref="EnterrarSetsDeMundosMortos"/> enterraria o Porunga na explosao e o **reinicio seguinte
	/// o desenterraria** -- que e exatamente a armadilha que este repo ja nomeou: *"regra num chamador e
	/// esquecida no outro"*.
	///
	/// A pergunta e `ZonaMorta` e nao `ZonaCondenada` de proposito, e e a MESMA que enterra: durante os
	/// cinco minutos de agonia o planeta ainda existe e o Porunga ainda esta la. Duas perguntas
	/// diferentes pra mesma coisa seriam duas respostas pra mesma coisa.
	///
	/// **NADA NOVO E GRAVADO POR CAUSA DISTO.** "O Porunga esta morto" nao e um campo: e a ausencia dele
	/// em `_sets` mais o `planetas-mortos.json`, que ja existe e ja e persistido. Um `bool MorreuComO
	/// Planeta` no `SetDeEsferas` seria um segundo lugar pra guardar a mesma verdade -- e o primeiro dia
	/// em que os dois discordassem seria um Porunga vivo num cadaver, de novo.
	/// ================================================================================================
	/// </summary>
	private void ErguerOSetEterno()
	{
		if (_sets.Any(s => s.Eterno)) { ManterOSetEterno(); return; }

		var zona = ZoneKey.Premade(Esferas.PlanetaEterno);
		if (_catalogo?.Get(zona) == null)
		{
			GD.PushWarning($"[server] esferas: {Esferas.PlanetaEterno} nao esta no manifesto de mapas -- "
						 + "o set eterno NAO nasce (a lore nao admite ele fora de Namek)");
			return;
		}

		if (ZonaMorta(zona))
		{
			GD.Print($"[server] esferas: {Esferas.PlanetaEterno} esta DESTRUIDO -- o set eterno NAO nasce. "
				   + "Ele volta no instante em que o planeta for restaurado (o desejo 'curar_planeta' "
				   + "pedido a um set de OUTRO mundo, ou o verb de admin 'Restore Planet' em orbita).");
			return;
		}

		Vec2 onde = PontoDeNascimento(zona);
		var s = new SetDeEsferas
		{
			Id = Esferas.IdDoSetEterno,
			Eterno = true,
			Ex = onde.X,
			Ey = onde.Y,
			Poder = Esferas.PoderDoEterno,
			Desejos = Esferas.DesejosDoEterno,
			OffTime = Esferas.OffTimeEterno,
			NomeDoDragao = "PORUNGA",
			TituloDoDragao = "O DRAGÃO DOS SONHOS",
			Dragao = "porunga",
			Folha = "namek",
		};
		s.PorZona(zona);
		_sets.Add(s);

		RefazerAsEsferas(s);
		AnunciarNoMundo("Lendas correm o universo: as Esferas do Dragão repousam em algum lugar de Namek...");
		GD.Print($"[server] esferas: set ETERNO erguido em {zona} @ ({onde.X:0},{onde.Y:0})");
	}

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--esferateste` e `--wipeteste`): o que o zelador muda fica so na memoria --
	/// o `esferas.json` continua com a espera de nascimento (0,4 ano) e o proximo reinicio rearma a espera do
	/// Porunga. Falso em jogo, sempre.
	/// </summary>
	public static bool ZeladorSoNaMemoriaDeTeste;

	/// <summary>
	/// O ZELADOR DO SET ETERNO -- `eternal_maintain()` (:400-419).
	///
	/// Cura save antigo (poder e numero de desejos de volta aos defines), levanta o set que alguem
	/// inertou, recria as sete se alguma sumiu, e corta a espera no teto de um mes. E o que faz o
	/// Porunga de Namek **nao morrer por desgaste** -- nem inercia, nem prazo, nem esfera perdida o
	/// tiram do jogo.
	///
	/// ============================ HA UMA COISA QUE ELE NAO CURA, E ELA E NOVA ============================
	/// Este zelador dizia *"nunca morrer de vez -- o unico set do jogo com essa garantia"*, e isso
	/// deixou de ser verdade: **o planeta acabar leva o set junto** (ver
	/// <see cref="EnterrarSetsDeMundosMortos"/>), e ele volta pela restauracao e so por ela.
	///
	/// O zelador **nao precisou de uma linha** por causa disso, e isso e o desenho e nao sorte: ele
	/// itera `_sets`, e um set enterrado nao esta mais la. Quem garante a ordem e o
	/// <see cref="TickDasEsferas"/>, que enterra ANTES de manter -- ao contrario, este laco recriaria
	/// as sete de um Porunga ancorado num cadaver, uma vez por segundo.
	/// ================================================================================================
	///
	/// ============================ O QUE ELE MUDA VAI PRO DISCO, E E ELE QUEM GRAVA ============================
	/// No DM o que o zelador escreve mora na ESTATUA, e a estatua vai inteira pro disco no `SaveWorld`
	/// seguinte (`SaveItems`, `MapSave.dm:108-114`), ao lado do `Year` (`World.dm:41`). La o reinicio le o
	/// prazo ja cortado, contado num relogio que nao andou com o servidor parado: a espera do eterno e
	/// 0,1 `Year` a partir da primeira manutencao (`:398` e `:404`, 65 s depois do `New()`), e reiniciar
	/// nao a rearma.
	///
	/// Aqui o corte do tique ficava SO NA MEMORIA (o `mexeu` de la nao sabia dele), e o `esferas.json`
	/// continuava com a espera de NASCIMENTO (0,4 ano, que o <see cref="RefazerAsEsferas"/> grava ao
	/// espalhar). Medido em 2026-10-09 com boot de verdade numa pasta vazia: o arquivo saiu com
	/// nascimento + 44,8 h e nao mudou em 12 s de tiques; o boot seguinte o regravou com REINICIO + 11,2 h.
	/// A espera do Porunga recomecava no primeiro reinicio de todo mundo recem-nascido -- e com o arquivo
	/// de um nascimento de 34 h atras o reinicio nem cortava: as esferas, que na memoria estavam
	/// acordadas desde a hora 11,2, voltavam apagadas por mais 10,8 h.
	///
	/// A GRAVACAO MORA AQUI, e nao em quem chama. Sao tres chamadores (o tique, a carga do disco e a
	/// restauracao de planeta, os dois ultimos pelo <see cref="ErguerOSetEterno"/>) e so a carga gravava
	/// depois, por gravar sempre: regra posta num chamador e a que o outro esquece. O portao da limpeza
	/// continua valendo -- quem o consulta e o `SalvarEsferas`.
	///
	/// E ELA SO ACONTECE QUANDO ALGO MUDOU -- senao seria um arquivo regravado por segundo, pra sempre.
	/// Depois do corte o teto anda com o relogio e o prazo fica pra tras dele: o zelador volta a nao ter
	/// o que fazer, e nao grava.
	/// ====================================================================================================
	/// </summary>
	private void ManterOSetEterno()
	{
		bool mudou = false;
		foreach (SetDeEsferas s in _sets.Where(x => x.Eterno))
		{
			double teto = PrazoEmSegundos(Esferas.SegundosDe(Esferas.TetoDeEsperaEterna));
			mudou |= s.Inerte || s.Poder != Esferas.PoderDoEterno || s.Desejos != Esferas.DesejosDoEterno
				  || s.OffTime != Esferas.OffTimeEterno || s.AtivoEm > teto;

			s.Inerte = false;
			s.Poder = Esferas.PoderDoEterno;
			s.Desejos = Esferas.DesejosDoEterno;
			s.OffTime = Esferas.OffTimeEterno;
			if (s.AtivoEm > teto) s.AtivoEm = teto;

			if (_esferas.Count(e => e.Set == s.Id) < Esferas.Total) RefazerAsEsferas(s);
		}

		if (mudou && !ZeladorSoNaMemoriaDeTeste) SalvarEsferas();
	}

	// =====================================================================
	// A MORTE DO PLANETA LEVA O SET INTEIRO
	// =====================================================================
	/// <summary>
	/// **O MUNDO ACABOU: A ESTATUA E AS SETE VIRAM PO.** O pedido do dono, literal -- *"sim porunga
	/// morre em namek quando namek explode, so voltando quando o planeta e restaurado pelas esferas de
	/// outro lugar"*.
	///
	/// ============================ APAGAR, E NAO INERTAR ============================
	/// O gesto ja existia inteiro (<see cref="DerrubarAEstatua"/>: tira as sete de `_esferas`, tira o
	/// set de `_sets`, fecha o dragao de pe) e ele e o unico que casa com o pedido. Inertar deixaria
	/// **lixo consultavel** -- um set que o `db_ver` ainda descreve, que o radar ainda pode indexar, e
	/// que ocupa a zona pro `_sets.Any(s => s.Zona.Hash == ...)` do <see cref="ErguerEstatua"/> pra
	/// sempre. Era esse o estado de hoje medido na Fase 0, e ele era PIOR que a morte: um set inerte,
	/// inalcancavel (o pouso e recusado, `z02_Namek.passagens` esta vazio) e insalvavel (o
	/// `ReviverOSet` exige o criador **em pe no planeta**).
	/// ==========================================================================
	///
	/// ============================ E VALE PRO SET DE JOGADOR TAMBEM -- COM UMA DIFERENCA QUE E O SISTEMA INTEIRO ============================
	/// A regra e uma so: **set ancorado em mundo morto nao existe**. O que muda e a VOLTA, e ela nao e
	/// uma excecao escrita em lugar nenhum -- ela cai fora sozinha do que cada set E:
	///
	///   * o ETERNO e uma LEI (`ETERNAL_DB_*`, `Dragonballs.dm:369-372`): poder, pedidos, prazo, nome e
	///     planeta sao `#define`. Ele se reconstroi inteiro de constantes, e por isso
	///     <see cref="ErguerOSetEterno"/> o traz de volta na restauracao **sem que nada precise ter sido
	///     guardado**;
	///   * o DE JOGADOR e uma OBRA: `CriadorSig`, o `TemSupremo` que custou 2.000.000 de zeni, o `Ciclo`
	///     que e o endereco das sete. Nada disso e derivavel de constante nenhuma, entao ele **nao
	///     volta**. Isso nao e um castigo inventado: o `Destroy_Statue` do proprio DM ja apaga as sete
	///     *"para sempre"* por um soco de qualquer um, e um planeta explodindo e maior que um soco.
	///
	/// **E ele NAO fica preso**: o bloqueio de erguer e por ZONA e nao por pessoa (ver
	/// <see cref="ErguerEstatua"/>), entao restaurado o planeta a zona esta livre e o mesmo Namekuseijin
	/// ergue outra. Era justamente esta saida que o set inerte trancava.
	/// ==========================================================================================================================================
	///
	/// **QUEM ESTAVA COM UMA ESFERA NA MAO PERDE A ESFERA, E E AVISADO.** A Fase 0 rastreou o que
	/// acontecia sem isto e o resultado era pior que perder: o corpo era evacuado pro espaco, o item 3
	/// do <see cref="TickDasEsferas"/> largava a esfera no vacuo e a policia de planeta (item 4) a
	/// **teleportava de volta pro cadaver** um segundo depois -- a esfera some da mao sem uma linha de
	/// texto e reaparece num lugar onde ninguem pode pisar. Perda calada e o pior dos dois mundos.
	///
	/// O crivo e o SET e nao a posicao da esfera, e a diferenca importa: quem estava em Namek carregando
	/// uma esfera de um set da Terra continua com ela (o set dele esta vivo, e a policia a manda pra
	/// casa) -- morre o set de quem morreu o planeta, e so.
	///
	/// ============================ UM FUNIL PRAS TRES PORTAS ============================
	/// Mesmo desenho (e mesmo motivo) do funil das tres quedas de esfera logo abaixo, no
	/// <see cref="TickDasEsferas"/>. Ha tres jeitos de um set acabar ancorado num mundo que nao existe,
	/// e nenhum deles pode depender de alguem LEMBRAR da regra:
	///
	///   1. **o commit** (`ConsumarDestruicao`) -- o mundo acaba com o set em pe. E o instante, e e de
	///      la que sai o anuncio na hora certa;
	///   2. **a carga do disco** (`CarregarEsferas`) -- o arquivo traz o set e o livro dos mortos traz o
	///      cadaver. Sem esta, reiniciar o servidor desenterraria o Porunga;
	///   3. **o tique** (`TickDasEsferas`) -- a rede pras portas que escrevem o registro dos mortos sem
	///      passar pelo commit (o verb de admin, a bancada, e o chamador que ainda nao existe).
	///
	/// As tres chamam ESTE metodo. Nenhuma delas repete uma linha da regra.
	/// ==============================================================================
	///
	/// <returns>Quantos sets foram enterrados. E o que a bancada le -- e o que o log do commit soma.</returns>
	/// </summary>
	private int EnterrarSetsDeMundosMortos()
	{
		// Black Star em planeta morto espalha de novo, mesmo sem estatua naquele mundo.
		RecolherNegrasDePlanetasMortos();
		List<SetDeEsferas> caidos = [.. _sets.Where(s => ZonaMorta(s.Zona))];
		if (caidos.Count == 0) return 0;

		foreach (SetDeEsferas s in caidos)
		{
			ZoneKey zona = s.Zona;

			// O AVISO SAI ANTES DA LISTA SER MEXIDA: depois do `RemoveAll` nao ha mais de quem falar.
			foreach (Esfera e in _esferas.Where(x => x.Set == s.Id && x.Portador != 0))
				if (_players.TryGetValue(e.Portador, out ServerPlayer? quem))
					Avisar(quem, $"a {Esferas.NomeDaEsfera(e.Numero)} vira pó na sua mão -- "
							   + $"{NomeDoPlaneta(zona.Name)} não existe mais.");

			_esferas.RemoveAll(x => x.Set == s.Id);
			_sets.Remove(s);

			// O DRAGAO DE PE CAI JUNTO. Sem isto o `_invocacoes` guarda um set que nao existe: o
			// `MandarEsferas` desenharia um dragao orfao e o `db_desejar` acharia a invocacao pra um
			// `SetPorId` nulo. E o mesmo fecho que o `DerrubarAEstatua` faz, pela mesma razao.
			FecharAInvocacao(s.Id, "");

			// A ZONA FICA SABENDO. Normalmente ela esta vazia (o commit ja evacuou todo mundo antes de
			// chamar isto), e o custo e um laco sobre `_players` -- mas este funil tambem roda pelo
			// tique, onde a zona nao tem essa garantia, e o `DerrubarAEstatua` avisa pelo mesmo motivo.
			MandarEsferas(zona);

			// (2026-12-06, o pedido 302) o mundo ouve o fim do set do SERVIDOR, uma vez: a copia de cada jogador cai junto, calada
			if (!EhCopia(s)) AnunciarEsferas(s.Eterno
				? $"As Esferas do Dragão de {NomeDoPlaneta(zona.Name)} se apagam junto com o mundo que as "
				  + $"guardava. {s.NomeDoDragao} não atende mais a ninguém."
				: $"A Estátua do Dragão de {NomeDoPlaneta(zona.Name)} vira pó com o planeta, e as sete "
				  + "esferas com ela.");

			GD.Print($"[esferas] set {s.Etiqueta} ENTERRADO: o planeta foi destruido"
				   + (s.Eterno ? " -- o set ETERNO so volta se o planeta for restaurado" : ""));
		}

		SalvarEsferas();
		return caidos.Count;
	}

	// =====================================================================
	// NASCER E ESPALHAR
	// =====================================================================
	/// <summary>
	/// UM PRAZO DE SET, em segundos INTEIROS do <see cref="TempoDoMundo"/>.
	///
	/// ============================ POR QUE O PRAZO NAO CARREGA O MILISSEGUNDO ============================
	/// `TempoDoMundo` e o relogio de parede com precisao de milissegundo (`GameServer.Ceu.cs:51`), e um
	/// prazo medido em MESES in-game nao tem o que fazer com a fracao de segundo em que ele nasceu. No DM
	/// isso nem podia acontecer: `ActiveYear = Year + 0.4` soma numa contagem de ANOS.
	///
	/// E ha uma segunda razao, medida: o `esferas.json` do set eterno e o unico arquivo do mundo cujo
	/// conteudo carrega o INSTANTE em que ele nasceu. Com o milissegundo dentro, o MESMO estado gravado
	/// duas vezes rende arquivos de tamanhos diferentes (`...123.456` contra `...123.4`), e o retrato de
	/// conjunto da `--wipeteste` -- que compara "primeiro boot" com "depois de limpar" pelo tamanho do
	/// arquivo -- ficaria vermelho por SORTEIO, umas vezes sim e outras nao. Prazo inteiro faz os dois
	/// estados serem o mesmo byte a byte, que e o que eles de fato sao.
	/// ================================================================================================
	/// </summary>
	private double PrazoEmSegundos(double daquiAQuantosSegundos) =>
		Math.Floor(TempoDoMundo + daquiAQuantosSegundos);

	/// <summary>
	/// `RecreateBalls()` (:103-129) -- apaga as que existirem e cria as sete de novo, ja espalhadas.
	///
	/// A ESPERA DE NASCIMENTO E LITERAL (`ActiveYear = Year + 0.4`, :108): as sete nascem INERTES por
	/// quatro meses in-game. E o que impede erguer a estatua e pedir no minuto seguinte -- e e a
	/// unica coisa que separa "criar um set" de "ter um desejo".
	/// </summary>
	private void RefazerAsEsferas(SetDeEsferas s)
	{
		_esferas.RemoveAll(e => e.Set == s.Id);

		if (TempoDoMundo >= s.AtivoEm)
			s.AtivoEm = PrazoEmSegundos(Esferas.SegundosDe(Esferas.EsperaDeNascimento));
		s.Pedidos = 0;

		for (int n = 1; n <= Esferas.Total; n++)
		{
			var e = new Esfera { Set = s.Id, Numero = n };
			e.PorZona(s.Zona);
			_esferas.Add(e);
		}

		EspalharOSet(s);
	}

	/// <summary>
	/// **`Scatter()`** (:245-278) -- as sete voam e caem em pontos novos do planeta do set.
	///
	/// ============================ O CICLO ANDA UMA VEZ, PRO SET INTEIRO ============================
	/// Se cada esfera avancasse o proprio ciclo, duas espalhadas seguidas dariam a mesma posicao pra
	/// esferas diferentes em ciclos diferentes -- e a sequencia deixaria de ser reproduzivel a partir
	/// de um numero so. Um ciclo por SET e o que faz `(seed, set, numero, ciclo)` ser um endereco.
	/// ==========================================================================================
	///
	/// O QUE NAO FOI PORTADO, e esta escrito porque e visivel: o VFX do DM (`:248-265`) cria um
	/// `/obj/attack/blast` DE VERDADE, com `Pow=20` e `BP=500000`, e o solta com `walk_rand`. E um
	/// projetil que machuca quem estiver no caminho -- quase certamente sem intencao. Aqui o risco
	/// dourado e coisa do cliente (ver `EsferaDesenhada`), e nao um tiro.
	/// </summary>
	private void EspalharOSet(SetDeEsferas s)
	{
		s.Ciclo++;
		// (2026-10-21) O sal e sorteado de verdade. O ciclo so conta. Sal fixo (bancada) repete o lugar.
		s.GravarSal(SalFixoDeTeste ? EsferasNegras.SalCravado : SortearSalNovo(s.LerSal()));
		ZoneKey zona = s.Zona;
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(zona);

		foreach (Esfera e in _esferas.Where(x => x.Set == s.Id))
		{
			e.Portador = 0;
			e.PorZona(zona);
			Assentar(e, s, mapa);
		}

		SalvarEsferas();
		MandarEsferas(zona);
	}

	/// <summary>
	/// Poe a esfera numa vaga do habitat da zona, escolhida pelo sal guardado no set.
	/// Sem mapa (planeta gerado que ninguem visitou) fica o bilhete <see cref="Esfera.PrecisaAssentar"/>.
	/// </summary>
	private void Assentar(Esfera e, SetDeEsferas s, ZoneCollision? mapa)
	{
		const int t = ZoneCollision.TileSize;
		if (EsferaForaDoHabitatDeTeste) { AssentarForaDoHabitat(e); return; }
		Habitat? habitat = mapa != null ? HabitatDaZona(s.Zona) : null;
		if (habitat is not { Vagas: > 0 })
		{
			e.PrecisaAssentar = true;
			return;
		}
		ulong lugar = EsferasNegras.LugaresDoSal(s.LerSal(), habitat.Vagas)[Math.Clamp(e.Numero, 1, Esferas.Total) - 1];
		(int x, int y) = habitat.Vaga(lugar);
		e.X = x * t + t / 2f;
		e.Y = y * t + t / 2f;
		e.PrecisaAssentar = false;
	}

	/// <summary>O defeito injetado: celula (0,0), que o habitat recusa (borda, agua ou ilhota).</summary>
	private static void AssentarForaDoHabitat(Esfera e)
	{
		const int t = ZoneCollision.TileSize;
		e.X = t / 2f;
		e.Y = t / 2f;
		e.PrecisaAssentar = false;
	}

	// =====================================================================
	// CONSULTA
	// =====================================================================
	public SetDeEsferas? SetPorId(int id) =>
		id == EsferasNegras.IdDoSet ? _setNegro : _sets.Find(s => s.Id == id);

	/// <summary>O set esta VALENDO agora? E a soma das duas mortes: a espera e a inercia.</summary>
	public bool SetAtivo(SetDeEsferas s) => !s.Inerte && TempoDoMundo >= s.AtivoEm;

	/// <summary>As esferas de uma zona que estao NO CHAO (as carregadas viajam com o corpo).</summary>
	private List<Esfera> EsferasNoChaoDe(ZoneKey z) =>
		[.. _esferas.Where(e => e.Portador == 0 && e.Zona.Hash == z.Hash)];

	/// <summary>Quantas esferas deste set alguem carrega. E o que a aba e o radar mostram.</summary>
	public int QuantasCarrega(int jogador) => _esferas.Count(e => e.Portador == jogador);

	// =====================================================================
	// O TIQUE -- a policia de planeta, a reativacao e a queda
	// =====================================================================
	/// <summary>
	/// DEFEITO INJETADO (bancada `--esferateste`): o set que acorda so avisa a zona se tiver pedido gasto pra
	/// zerar. O recem-nascido (contagem em zero) acorda calado, e quem esta parado no planeta continua com a
	/// estatua e as sete apagadas na tela -- o que este port fez ate 2026-10-09. Falso em jogo, sempre.
	/// </summary>
	public static bool AcordarCaladoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--menudodragaoteste`): a contagem de pedidos volta a zero em TODO tique de set
	/// acordado, e nao so quando ele acorda -- com o dragao de pe, cada segundo devolve os pedidos ja gastos. E o
	/// que este port fez ate 2026-10-10. Falso em jogo, sempre.
	/// </summary>
	public static bool ContagemZeraTodoTiqueDeTeste;

	/// <summary>
	/// UMA VEZ POR SEGUNDO. Seis coisas, todas baratas -- a lista tem sete itens por set.
	///
	/// A PRIMEIRA E O ENTERRO (`-1`) e ela vem antes do zelador do eterno, e nao por gosto de ordem:
	/// ver o bloco la embaixo e o cabecalho do <see cref="EnterrarSetsDeMundosMortos"/>.
	///
	/// O DM roda isto num `spawn(100)` por ESFERA, ou seja sete corrotinas por set. Aqui e um laco no
	/// tique de segundo, junto da conquista e das sagas, pela mesma razao que o cabecalho da invasao
	/// registra: *"nao ha rotina pra morrer, so um dicionario que o tique varre"*.
	/// </summary>
	private void TickDasEsferas()
	{
		double agora = TempoDoMundo;
		bool mexeu = false;
		var zonasPraAvisar = new HashSet<ulong>();

		// ---------------------------------------------------------- -1. o mundo do set acabou?
		// ============================ A REDE, E ELA VEM **ANTES** DO ZELADOR ============================
		// O funil da morte e chamado no instante do commit (`ConsumarDestruicao`), que e a unica porta de
		// PRODUCAO que mata um planeta. Esta segunda chamada existe porque o registro dos mortos tem
		// outras portas -- a carga do disco no boot, o verb de admin, a bancada -- e a regra so tem valor
		// se ela nao depender de alguem LEMBRAR de chama-la. Custa uma comparacao por set por segundo, e
		// `_sets` tem uma mao cheia de itens.
		//
		// A ORDEM E O QUE IMPEDE UM ABSURDO: o `ManterOSetEterno` **recria as sete** quando faltam
		// (`:464`). Rodando ele antes, um Porunga ancorado num cadaver teria as sete refeitas neste
		// segundo e enterradas no proximo, pra sempre -- um set piscando dentro de um planeta que nao
		// existe. Enterrar primeiro tira o set da lista, e o zelador nao encontra o que manter.
		// ==========================================================================================
		EnterrarSetsDeMundosMortos();

		// O ZELADOR GRAVA SOZINHO o que ele muda, e por isso nao passa pelo `mexeu` deste tique. Ver nele.
		ManterOSetEterno();

		// (2026-10-31, o pedido 195) AS COPIAS DE CADA JOGADOR nascem (com o modo ligado), seguem a estatua delas e somem com ela -- depois de
		// enterrar e de manter o eterno, pra a copia nunca nascer de um set que acabou de cair. Ver `GameServer.EsferasPorJogador.cs`.
		ManterAsCopiasDasEsferas();

		// ---------------------------------------------------------- 0. a divida do "Mais Forte do Universo"
		// ============================ ELA PRECISA DE UM RELOGIO QUE ANDA SOZINHO ============================
		// O `Aging.dm:114-122` mora no `AgeCheck`, que o DM chama do login e do virar do ANO -- e o virar
		// do ano la acontece sozinho, com o servidor de pe. Este port **nao tinha calendario** quando
		// isto foi escrito (a idade so andava por gesto; desde 2026-12-02 ela anda pelo relogio), e pendurar a
		// cobranca so no login deixaria de fora justamente quem fica online -- e quem pede este desejo
		// vai ficar online: ele acabou de virar o ser mais forte do universo.
		//
		// Aqui, no tique de SEGUNDO que ja existe pras esferas, e uma comparacao por jogador. E o preco
		// do desejo e o unico prazo deste sistema que nao pode depender de alguem deslogar.
		// ================================================================================================
		// ============================ E O RECORTE E `Pessoas`, E ISSO FOI MEDIDO ============================
		// A primeira versao varria `Jogadores` (dono na tela), e a bancada a pegou: o desejo alcanca
		// **`EhPessoa`** (ver o cabecalho de `Pessoas`), entao a divida pode nascer num corpo que
		// `Jogadores` nao enxerga -- e ali ela nunca seria cobrada. Quem concede e quem cobra tem que
		// varrer a MESMA lista, senao o preco do desejo depende de quem o recebeu.
		//
		// O BONECO DO CORPO LARGADO FICA DE FORA (`DonoDoCorpoLargado != 0`) porque ele **compartilha a
		// Ficha do dono**: cobrar nele mataria a copia e nao a pessoa -- e a pessoa esta na lista.
		// ================================================================================================
		foreach (ServerPlayer p in Pessoas.Where(p => p.DonoDoCorpoLargado == 0).ToList())
			if (p.Ficha.sw_doom_year > 0) ConferirDividaDoSupremo(p);

		// ---------------------------------------------------------- 1. o set volta a valer
		foreach (SetDeEsferas s in _sets)
		{
			// ============================ A VIRADA TEM TRINCO PROPRIO, E ELE E O `IsInactive` DO DM ============================
			// No original cada esfera guarda `IsInactive` (`Dragonballs.dm:166`) e o `Tick()` dela troca o
			// `icon_state` sozinho quando `ActiveYear <= Year` (`:282-286`): quem esta olhando ve acender. Aqui o
			// "acordado" e conta de relogio (`SetAtivo`) e a tela so muda quando sai um `S2C.Esferas` novo -- alguem
			// tem que notar a VIRADA e avisar a zona.
			//
			// Quem notava era so o `Pedidos != 0` de baixo, e ele enxerga apenas o set que GASTOU pedido. O set
			// recem-nascido tem a contagem em zero (`RefazerAsEsferas`) e acordava calado. Medido em 2026-10-09 na
			// `--esferateste`, lendo o fio de quem ficou parado no planeta, nas quatro portas de nascimento (erguer,
			// refazer, o Porunga de um mundo novo, o eterno refeito pelo zelador): passada a espera o `db_ver`
			// respondia ACORDADAS e o radar achava as sete, nenhum pacote saia, e a tela continuava com a estatua e
			// as sete apagadas. Sair do planeta e voltar acendia: a troca de zona reenvia o pacote.
			//
			// O TRINCO E O QUE O ULTIMO TIQUE VIU (`VistoAcordado`), reescrito a cada tique: o aviso sai no tique em
			// que o set aparece acordado pela primeira vez, e so nele. Sem trinco seria um pacote por segundo pra
			// todo set acordado do mundo, pra sempre.
			// ================================================================================================================
			bool acordado = !s.Inerte && agora >= s.AtivoEm;
			bool virou = acordado && !s.VistoAcordado;
			if (virou && !AcordarCaladoDeTeste) zonasPraAvisar.Add(s.Zona.Hash);
			s.VistoAcordado = acordado;

			// `WishCount = 0` NA REATIVACAO (:286). O comentario do DM explica que sem isso o SEGUNDO
			// uso do mesmo set falhava pra sempre -- o contador nunca voltava a zero.
			if (!acordado || s.Pedidos == 0) continue;

			// ============================ NA REATIVACAO, E SO NELA ============================
			// O DM zera dentro do `if(IsInactive == 1)` (`:282-286`): so o set que DORMIA e acordou. Esta linha
			// zerava todo set ACORDADO com contagem diferente de zero, a cada tique -- e o set de 2 ou 3 pedidos
			// fica acordado ENTRE um pedido e o seguinte, com o dragao de pe. Medido em 2026-10-09 num Porunga
			// (3 pedidos), um `db_desejar dinheiro` e um tique de cada vez: 7 concedidos em 7 tentativas, a
			// contagem 1->0 sete vezes, set acordado e dragao de pe no fim. Desejo ilimitado pra todo set com
			// mais de um pedido.
			//
			// ZERA EM DOIS CASOS, e os dois sao "o set dormiu e voltou":
			//   * A VIRADA (o trinco de cima), sem dragao de pe. O dragao de pe na virada so acontece a quem
			//     invoca e pede no mesmo segundo em que o set acorda, antes deste tique: o pedido dele conta.
			//     O primeiro tique depois de um reinicio tambem e virada (o trinco e de sessao), e a contagem
			//     parcial volta a zero ali -- como no DM, onde o `WishCount` e `tmp` (`Dragonballs.dm:161`).
			//   * A CONTAGEM ESGOTADA ACHADA ACORDADA: esgotar poe o set pra dormir na mesma chamada
			//     (`ContarUmDesejo`), entao so se chega aqui depois da espera. Cobre o set que dormiu e acordou
			//     sem tique nenhum no meio (o servidor desligado; a bancada que adianta o relogio).
			// A contagem PARCIAL de um set que continua acordado fica: e o que resta desta ativacao, pra esta
			// invocacao e pra proxima.
			// ==================================================================================
			bool reativou = virou && !_invocacoes.ContainsKey(s.Id);
			if (!reativou && s.Pedidos < s.Desejos && !ContagemZeraTodoTiqueDeTeste) continue;

			s.Pedidos = 0;
			mexeu = true;
			zonasPraAvisar.Add(s.Zona.Hash);
		}

		// ---------------------------------------------------------- 2. o criador morreu (:290-292)
		foreach (SetDeEsferas s in _sets)
		{
			if (s.Eterno || s.Inerte || s.CriadorSig.Length == 0) continue;

			ServerPlayer? criador = Jogadores.FirstOrDefault(
				p => string.Equals(p.Assinatura, s.CriadorSig, StringComparison.Ordinal));

			// ============================ SO PEGA O CRIADOR ONLINE, E ISSO E DO ORIGINAL ============================
			// No DM o `Creator` e uma var `tmp` (nao vai pro save) e a condicao e
			// `!isnull(Creator) && Creator.dead` -- ou seja, depois de um reboot ela e FALSA ate o
			// `RefreshCreator()` reencontrar o mob. Um criador que morre offline nao inerta nada.
			//
			// Copiar a letra aqui e de proposito: a alternativa (guardar "ele esta morto" no disco)
			// mataria sets de gente que morreu uma vez ha tres meses e nunca mais voltou, e o unico
			// jeito de levantar e o proprio criador vivo. Seria mais severo que o original.
			// ==================================================================================================
			if (criador?.Ficha.dead != true) continue;

			s.Inerte = true;
			mexeu = true;
			zonasPraAvisar.Add(s.Zona.Hash);
			GD.Print($"[esferas] set {s.Etiqueta} ficou inerte: o criador {s.CriadorNome} morreu");
		}

		// ---------------------------------------------------------- 3. quem carrega ainda pode?
		foreach (Esfera e in _esferas)
		{
			if (e.Portador == 0) continue;

			// ============================ UM FUNIL PRAS TRES QUEDAS ============================
			// O DM tem tres lugares diferentes: `KO.dm:75-76` (nocaute derruba), `Login.dm:217` (o
			// logout ESPALHA) e `Admin.dm:187/200` (reboot joga no chao). Sao tres regras que dizem a
			// mesma coisa -- *"esfera nao fica com quem nao esta de pe"* -- e este projeto ja pagou
			// caro por regra ligada em um chamador e esquecida no outro.
			//
			// Aqui a pergunta e uma so, e ela cobre inclusive o caso que o DM NAO cobre: trocar de
			// zona carregando as sete (o corpo entra numa nave, na Sala do Tempo, no Outro Mundo).
			// ==============================================================================
			ServerPlayer? quem = _players.GetValueOrDefault(e.Portador);
			// (2026-10-18) ...e o SOLDADO DE SAGA, que nao e jogador, segura a que pegou (`CarregaComoSoldado`, `GameServer.TropaDaSaga.cs`) -- com
			// a mesma regra de pe: nocauteado ou morto, ela cai, e e so assim que ela volta pros jogadores.
			bool podeCarregar = quem != null && (quem.Peer != null || CarregaComoSoldado(quem)) && !quem.Ficha.dead && !quem.Ficha.KO;

			// (2026-10-19) ...E ELA ANDA COM ELE POR DENTRO DO PLANETA DELA -- a caverna, o Lookout (dono: *"locais como cavernas, lookout
			// etc vc pode ir pq ainda estao dentro do planeta"*). Antes a pergunta era "a mesma zona", e toda porta derrubava. A zona e o
			// ponto dela seguem o corpo (`AcompanharOPortador`). Ver `GameServer.EsferasNaMochila.cs`.
			if (podeCarregar && SetPorId(e.Set) is { } doSet && DentroDoPlanetaDoSet(quem!.Zone, doSet)) { AcompanharOPortador(e, quem); continue; }

			// A ESFERA CAI ONDE O CORPO ESTAVA -- nocaute, morte, logout ou troca de zona, o mesmo
			// gesto. Se ele levou a esfera pra outro mundo, a policia (4) a devolve no segundo
			// seguinte; e o `container` do DM perdendo o dono e o `OnRelease` pondo no chao.
			//
			// SEM CORPO NENHUM (logout) ela fica exatamente onde estava: nao ha "onde ele estava" pra
			// perguntar, e inventar a origem da zona a poria dentro de uma parede.
			e.Portador = 0;
			if (quem != null) { e.X = quem.Pos.X; e.Y = quem.Pos.Y; e.PorZona(quem.Zone); }
			// O SOLDADO DERROTADO SOLTA A ESFERA, e o planeta ouve -- e a recompensa de quem o derrubou (`GameServer.TropaDaSaga.cs`).
			if (quem != null && EhSoldado(quem)) AvisarQueOSoldadoSoltou(quem, e);
			mexeu = true;
			zonasPraAvisar.Add(e.Zona.Hash);
		}

		// ---------------------------------------------------------- 4. a policia de planeta (:323-329)
		foreach (SetDeEsferas s in _sets)
		{
			ZoneKey zona = s.Zona;
			ZoneCollision? mapa = MapaDaZonaOuCatalogo(zona);

			foreach (Esfera e in _esferas.Where(x => x.Set == s.Id))
			{
				if (e.Portador != 0) continue;   // carregada: o DM pula a checagem (`if(!container)`)

				// (2026-10-19) NO CHAO DA CAVERNA OU DO LOOKOUT ELA FICA: e chao do planeta dela (`DentroDoPlanetaDoSet`), e quem a
				// carregou ate la pode larga-la la.
				if (!DentroDoPlanetaDoSet(e.Zona, s))
				{
					// FORA DO PLANETA DELA: volta. **Nao da pra levar uma esfera pra outro mundo** --
					// e a regra que faz reunir as sete ser uma viagem, e nao um saque.
					e.PorZona(zona);
					Assentar(e, s, mapa);
					mexeu = true;
					zonasPraAvisar.Add(zona.Hash);
					continue;
				}

				// O BILHETE DO ASSENTAMENTO: a zona nasceu, agora ha mapa. Ver `Esfera.PrecisaAssentar`.
				if (e.PrecisaAssentar && mapa != null)
				{
					Assentar(e, s, mapa);
					zonasPraAvisar.Add(zona.Hash);
				}
			}
		}

		// ---------------------------------------------------------- 5. o dragao vai embora sozinho
		foreach (Invocacao inv in _invocacoes.Values.ToList())
		{
			if (agora < inv.ExpiraEm) continue;
			// A FRASE NAO PODE DIZER "ninguem pediu nada" de um dragao que ja atendeu um pedido e esperava o
			// seguinte (o set de 2 ou 3 pedidos, com a espera renovada a cada um -- ver `ContarUmDesejo`).
			FecharAInvocacao(inv.Set, SetPorId(inv.Set) is { Pedidos: > 0 }
				? "O dragão cansa de esperar pelo próximo pedido e desaparece nas nuvens."
				: "O dragão desaparece nas nuvens sem que ninguém tenha pedido nada.");
		}

		foreach (ulong h in zonasPraAvisar) MandarEsferasPorHash(h);
		if (mexeu) SalvarEsferas();

		// ---------------------------------------------------------- 6. a janela de quem olha um dragao
		// DEPOIS DOS CINCO DE CIMA: sao eles que mudam o que ela mostra (o set acordou, o dragao foi embora, a
		// contagem voltou a zero). Ver `GameServer.MenuDoDragao.cs`.
		SincronizarOsMenusDoDragao();

		// O DISCO DO DRAGON RADAR le o estado que este tique acabou de fechar. Ver `GameServer.RadarDeEsferas.cs`.
		TickDasNegras();
		TickDoRadarDeEsferas();

		// (2026-10-19) ...E A MOCHILA de quem ganhou ou perdeu esfera por fora (a queda do item 3, o espalhar, o set que acordou e
		// trocou a pedra pela esfera acesa). Ver `GameServer.EsferasNaMochila.cs`.
		SincronizarAsEsferasNasMochilas();
	}

	// =====================================================================
	// PEGAR E LARGAR -- `Get()` / `Drop()` (:344-355)
	// =====================================================================
	private Esfera? EsferaPerto(ServerPlayer pl) => _esferas
		.Where(e => e.Portador == 0 && e.Zona.Hash == pl.Zone.Hash && VeAEsfera(pl, e)   // (2026-10-31, o pedido 195) so as que ele enxerga
					&& Math.Abs(e.X - pl.Pos.X) <= Esferas.AlcanceDePegar
					&& Math.Abs(e.Y - pl.Pos.Y) <= Esferas.AlcanceDePegar)
		.OrderBy(e => (e.X - pl.Pos.X) * (e.X - pl.Pos.X) + (e.Y - pl.Pos.Y) * (e.Y - pl.Pos.Y))
		.FirstOrDefault();

	private void PegarEsfera(ServerPlayer pl)
	{
		// `if(usr.KO) return` (:346). Quem esta no chao nao cata nada -- e a mesma linha que faz o
		// nocaute derrubar as que ele ja tinha (ver o funil do tique). O morto DE PE cata (2026-10-17): o chao e o do
		// cadaver (`CaidoPelaMorte`), e nao o `dead` cru.
		if (pl.Ficha.KO || CaidoPelaMorte(pl)) { Avisar(pl, "você não consegue nem se levantar."); return; }

		// (2026-10-19) AO LEME, NAO: nave nenhuma leva esfera (dono: *"naves e espaco vc e bloqueado de ir com elas"*) -- e quem pilota um
		// pod continua no chao do planeta, com a mao ao alcance dela. Ver `GameServer.EsferasNaMochila.cs`.
		if (PilotandoPorFecho(pl.Id) && !PegaDeDentroDaNaveDeTeste)
		{ Avisar(pl, "de dentro de uma nave não dá pra pegar uma Esfera do Dragão -- nave nenhuma leva uma."); return; }

		if (EsferaPerto(pl) is not { } e)
		{
			if (TentarPegarNegra(pl)) return;
			Avisar(pl, "não há nenhuma Esfera do Dragão ao seu alcance.");
			return;
		}

		e.Portador = pl.Id;
		SalvarEsferas();
		MandarEsferas(pl.Zone);
		// (2026-10-19) ...E ELA VAI PRA MOCHILA (dono), com o sprite do chao: a tela recebe o slot na hora.
		MandarMochila(pl);

		SetDeEsferas? s = SetPorId(e.Set);
		int quantas = QuantasCarrega(pl.Id);
		Avisar(pl, $"você pega a {Esferas.NomeDaEsfera(e.Numero)} e a guarda na mochila ({quantas}/{Esferas.Total} com você)"
				 + (s != null && !SetAtivo(s) ? " -- ela está apagada (pedra): o set ainda se refaz." : "."));
	}

	private void LargarEsferas(ServerPlayer pl)
	{
		List<Esfera> minhas = [.. _esferas.Where(e => e.Portador == pl.Id)];
		int negras = LargarNegras(pl);
		if (minhas.Count == 0 && negras == 0) { Avisar(pl, "você não está carregando nenhuma esfera."); return; }
		if (minhas.Count == 0) return;

		foreach (Esfera e in minhas)
		{
			e.Portador = 0;
			e.X = pl.Pos.X;
			e.Y = pl.Pos.Y;
			e.PorZona(pl.Zone);
		}
		SalvarEsferas();
		MandarEsferas(pl.Zone);
		MandarMochila(pl);   // (2026-10-19) os slots delas saem da mochila -- ver `GameServer.EsferasNaMochila.cs`
		Avisar(pl, $"você põe {minhas.Count} esfera(s) no chão.");
	}

	/// <summary>
	/// (2026-10-18) O CORPO QUE SAI DO MUNDO SOLTA O QUE CARREGAVA, ONDE ESTAVA. Chamado pelo `RemoverNpc` -- o soldado de saga e o unico corpo
	/// sem dono que carrega esfera (`GameServer.TropaDaSaga.cs`), e ele sai do mundo morto ou com a tropa indo embora. Sem isto a esfera ficaria
	/// no ponto em que ele a PEGOU: o funil das tres quedas (`TickDasEsferas`) poe a esfera onde o corpo esta, e um corpo que ja saiu nao esta
	/// em lugar nenhum.
	/// </summary>
	private void SoltarAsEsferasDoCorpo(ServerPlayer corpo)
	{
		if (EsferaSomeComOSoldadoDeTeste || !_esferas.Exists(e => e.Portador == corpo.Id)) return;
		foreach (Esfera e in _esferas.Where(e => e.Portador == corpo.Id))
		{
			e.Portador = 0;
			e.X = corpo.Pos.X;
			e.Y = corpo.Pos.Y;
			e.PorZona(corpo.Zone);
			if (EhSoldado(corpo)) AvisarQueOSoldadoSoltou(corpo, e);
		}
		SalvarEsferas();
		MandarEsferas(corpo.Zone);
	}

	/// <summary>
	/// DEFEITO INJETADO (`--chefesteste`, familia T): o soldado que sai do mundo leva a esfera junto pro lugar em que a pegou. Lido pelo
	/// <see cref="SoltarAsEsferasDoCorpo"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool EsferaSomeComOSoldadoDeTeste;

	/// <summary>A esfera caiu do soldado derrotado: o planeta ouve, e quem estiver perto vai buscar.</summary>
	private void AvisarQueOSoldadoSoltou(ServerPlayer soldado, Esfera e) =>
		AnunciarNoPlaneta(soldado.Zone, $"A {Jandirus.Core.Magic.Esferas.NomeDaEsfera(e.Numero)} cai de {soldado.Name}! Ela está no chão, onde ele estava.");

	// =====================================================================
	// A INVOCACAO -- `D_Wish` (:183-243)
	// =====================================================================
	/// <summary>
	/// AS SETE ESTAO JUNTAS? Conta as do MESMO set no alcance -- carregadas por quem invoca ou no
	/// chao ao redor.
	///
	/// ============================ A LETRA DO DM TEM UM DEFEITO, E AQUI ELE NAO ============================
	/// O laco do original (:187-190) e
	/// `for(var/obj/DB/A in view(1,usr)) if(A.BallID == BallID && !IsInactive) ballnum+=1` -- e o
	/// `!IsInactive` e do **SRC** (a esfera clicada), nao do `A` iterado. Efeito real: basta a esfera
	/// CLICADA estar ativa, e as outras seis sao contadas mesmo apagadas.
	///
	/// Na pratica as sete recarregam juntas, entao o defeito nunca aparecia. Copia-lo aqui seria
	/// copiar um acidente: o teste e do SET (<see cref="SetAtivo"/>), que e o que o DM quis dizer nas
	/// outras cinco linhas em que ele fala do assunto.
	/// ================================================================================================
	/// </summary>
	private List<Esfera> SeteJuntas(ServerPlayer pl, SetDeEsferas s) =>
		[.. _esferas.Where(e => e.Set == s.Id && VeOSet(pl, s)   // (2026-10-31, o pedido 195) so o set que ele enxerga
			&& (e.Portador == pl.Id
				|| (e.Portador == 0 && e.Zona.Hash == pl.Zone.Hash
					&& Math.Abs(e.X - pl.Pos.X) <= Esferas.AlcanceDaInvocacao
					&& Math.Abs(e.Y - pl.Pos.Y) <= Esferas.AlcanceDaInvocacao)))];

	private void InvocarODragao(ServerPlayer pl)
	{
		if (pl.Ficha.dead || pl.Ficha.KO) { Avisar(pl, "você não está em condições de invocar nada."); return; }

		// Black Star: na superficie, com as 7, e sem as 7 do set local juntas. No espaco, nao.
		if (Espaco.EhPlaneta(pl.Zone) && NegrasJuntas(pl) >= Esferas.Total)
		{
			int melhorLocal = 0;
			foreach (SetDeEsferas cand in _sets)
				melhorLocal = Math.Max(melhorLocal, SeteJuntas(pl, cand).Count);
			if (melhorLocal < Esferas.Total)
			{
				InvocarANegraSeCouber(pl);
				return;
			}
		}

		// QUAL SET: o das esferas que estao aqui. Perguntar ao jogador seria pedir que ele soubesse o
		// numero de um set -- que e um detalhe interno, e nao uma coisa que o mundo mostra.
		SetDeEsferas? s = null;
		List<Esfera> sete = [];
		foreach (SetDeEsferas cand in _sets)
		{
			List<Esfera> juntas = SeteJuntas(pl, cand);
			if (juntas.Count <= sete.Count) continue;
			s = cand;
			sete = juntas;
		}

		if (s == null || sete.Count == 0) { Avisar(pl, "não há Esferas do Dragão aqui."); return; }

		if (sete.Count < Esferas.Total)
		{
			Avisar(pl, $"só {sete.Count} das {Esferas.Total} esferas estão reunidas. "
					 + "Elas precisam estar com você ou no chão ao seu redor.");
			return;
		}

		// (2026-10-27) AS ESFERAS DE NAMEK SO ATENDEM QUEM FALA A LINGUA DOS NAMEKUSEIJINS: 75% dela (o pedido 121). As de Namek sao as do set
		// daquele mundo -- o Porunga eterno e qualquer set criado la. Ver `PorQueNaoFalaComOPorunga`, `GameServer.Linguas.cs`.
		// Num processo de bancada so vale quando a familia pede (as cenas antigas invocam com corpos forjados), como a zona segura.
		if (s.ZonaNome == "Namek" && (!ProcessoDeBancada.Value || LinguaDeNamekNaBancadaDeTeste)
			&& PorQueNaoFalaComOPorunga(pl) is { Length: > 0 } semALingua) { Avisar(pl, semALingua); return; }

		if (!SetAtivo(s))
		{
			// As duas mortes tem mensagens diferentes de proposito: uma passa, a outra pede alguem.
			Avisar(pl, s.Inerte
				? EstatuaSemCriador(s)
					? "as esferas estão INERTES -- quem as criou deixou de existir, e só um Namekuseijin do Clã do Dragão as desperta."
					: "as esferas estão INERTES -- só quem as criou pode despertá-las de novo."
				: $"as esferas ainda se refazem. Falta {(s.AtivoEm - TempoDoMundo) / 3600.0:0.#} h real(is).");
			return;
		}

		if (_invocacoes.ContainsKey(s.Id))
		{ Avisar(pl, $"{s.NomeDoDragao} já está de pé -- alguém está diante dele agora."); return; }

		if (s.Pedidos >= s.Desejos)
		{ Avisar(pl, "este set já deu tudo o que tinha nesta ativação."); return; }

		// (2026-10-19) O DRAGAO SO SOBE NO MUNDO DO SET, A CEU ABERTO. Com a esfera entrando em caverna e no Lookout (ver
		// `GameServer.EsferasNaMochila.cs`) as sete podem se juntar la dentro -- e o dragao de pe se desenha na zona do SET
		// (`MandarEsferas`): invocado no Lookout, ele subiria no ceu da Terra, longe de quem chamou. A ULTIMA RECUSA, e de proposito:
		// set apagado, inerte, com o dragao de pe ou sem pedido responde isso primeiro, de onde for -- e a `--porungateste` (passo 7) mede
		// "ainda se refazem" de quem junta as sete do Porunga longe de Namek.
		if (pl.Zone.Hash != s.Zona.Hash && !DragaoSobeForaDoSetDeTeste)
		{
			Avisar(pl, $"o dragão só se ergue a céu aberto, em {NomeDoPlaneta(s.ZonaNome)} -- aqui dentro ele não cabe.");
			return;
		}

		// (2026-10-19) AS SETE SAEM DA MOCHILA (dono: *"caso vc tenha as 7 no inventario e clique no verb q ja existe de invocar o dragao
		// elas vao sair do seu inventario"*): vao pro chao aos pes de quem invoca, e o resto e o de sempre -- depois do ultimo pedido, o
		// `ContarUmDesejo` as espalha de la. Ver `GameServer.EsferasNaMochila.cs`.
		TirarDaMochilaPraInvocacao(pl, sete);

		// O DRAGAO NASCE UM TILE AO NORTE de quem invocou -- `locate(src.x, src.y+1, src.z)` (:220),
		// com o Y invertido (no BYOND ele cresce pra cima).
		var onde = new Vec2(pl.Pos.X, pl.Pos.Y - ZoneCollision.TileSize);
		_invocacoes[s.Id] = new Invocacao
		{
			Set = s.Id,
			Invocador = pl.Id,
			Onde = onde,
			ExpiraEm = TempoDoMundo + SegundosDoDragaoDePe,
		};

		string separador = s.TituloDoDragao.Length > 0 ? ", " : "!";
		AnunciarEsferas($"{s.NomeDoDragao} diz: 'EU SOU {s.NomeDoDragao}{separador}{s.TituloDoDragao}! "
					  + "DIGA O SEU DESEJO!'");

		MandarEsferas(pl.Zone);
		AbrirOsDesejos(pl, s);
	}

	// ============================ O PONTO DE PLUGUE DA FASE 2, JA LIGADO ============================
	// `AbrirOsDesejos` e `PedirDesejo` moram em `GameServer.Desejos.cs`. O contrato que a Fase 1
	// escreveu aqui foi cumprido sem reabrir este arquivo: a entrada continua `(pl, s)`, o gate de
	// poder sai de `s`, quem concede chama `ContarUmDesejo` e quem desiste chama `FecharAInvocacao`.
	//
	// A LINGUA DOS DEUSES CONTINUA FORA DESTE CAMINHO, e o grep continua limpo: `godtongue` nao
	// aparece uma unica vez em `Dragonballs.dm`. Ela e portao EXCLUSIVO do Super Shenron.
	// ==========================================================================================

	/// <summary>
	/// **UM DESEJO FOI CONCEDIDO.** Funil unico -- a Fase 2 chama isto e mais nada.
	///
	/// Ele faz o fim do `D_Wish` (:233-239): conta, e quando o set se esgota poe as sete inertes com a
	/// espera proporcional (<see cref="Esferas.EsperaDepoisDoDesejo"/>) e as espalha em posicoes NOVAS.
	/// </summary>
	private void ContarUmDesejo(SetDeEsferas s)
	{
		s.Pedidos++;
		if (s.Pedidos < s.Desejos)
		{
			// ============================ O DRAGAO ESPERA O PROXIMO PEDIDO POR INTEIRO ============================
			// O prazo (`SegundosDoDragaoDePe`) era contado uma vez, da invocacao: quem tem tres pedidos tinha
			// os mesmos 120 s de quem tem um -- pra ler a lista, escolher o alvo e confirmar tres vezes. No DM
			// nao ha prazo: o dragao vive enquanto a caixa de `input()` esta aberta, e ela reabre a cada pedido
			// (`while(wishscount)`, `WishTable.dm:119`). Aqui cada pedido concedido devolve a espera cheia.
			// Nao e porta pra segurar o dragao de pe: so renova quem GASTA pedido, e pedido acaba.
			// =====================================================================================================
			if (!DragaoNaoRenovaAEsperaDeTeste && _invocacoes.TryGetValue(s.Id, out Invocacao? dePe))
				dePe.ExpiraEm = TempoDoMundo + SegundosDoDragaoDePe;
			SalvarEsferas();
			return;
		}

		if (s.Id == EsferasNegras.IdDoSet)
		{
			DepoisDoDesejoNegro();
			return;
		}

		s.AtivoEm = PrazoEmSegundos(
			Esferas.SegundosDe(Esferas.EsperaDepoisDoDesejo(s.OffTime, s.Pedidos, s.Desejos)));

		FecharAInvocacao(s.Id, $"{s.NomeDoDragao} some no céu, e as esferas se espalham pelo mundo.");
		EspalharOSet(s);
	}

	/// <summary>Tira o dragao de pe. Funil unico das tres saidas: prazo, desejo gasto e cancelamento.</summary>
	private void FecharAInvocacao(int set, string frase)
	{
		if (!_invocacoes.Remove(set, out Invocacao? inv)) return;
		if (frase.Length > 0) AnunciarEsferas(frase);

		SetDeEsferas? s = SetPorId(set);
		if (s != null) MandarEsferas(s.Zona);
		else if (_players.TryGetValue(inv.Invocador, out ServerPlayer? quem)) MandarEsferas(quem.Zone);
	}

	// =====================================================================
	// O RADAR -- `verb/Locate()` (Tier 1.5.dm:234-243)
	// =====================================================================
	/// <summary>
	/// ONDE ESTAO AS ESFERAS -- so pra quem tem o Dragon Radar na mochila.
	///
	/// ============================ AS DUAS REGRAS DO ORIGINAL QUE FICARAM ============================
	///   * **so no MESMO lugar** (`O.z == usr.z`, :237): o radar nao atravessa planeta. E o que
	///     obriga a viajar em vez de consultar;
	///   * **so as ATIVAS** (`if(!nD.IsInactive)`, :241): esfera recarregando nao aparece. E o que faz
	///     o intervalo entre invocacoes ser uma espera de verdade e nao uma contagem.
	///
	/// O QUE NAO FICOU: o DM imprime o resultado pra `view(src)` -- **todo mundo por perto le as
	/// coordenadas**. Isso e quase certamente um `to_chat` no alvo errado (o proprio verb e pessoal), e
	/// copia-lo transformaria o radar num alto-falante que entrega o achado de quem o comprou.
	/// ==========================================================================================
	/// </summary>
	private void UsarORadar(ServerPlayer pl)
	{
		if (pl.Mochila.Quantos("Dragon_Radar") <= 0)
		{ Avisar(pl, "você não tem um Dragon Radar."); return; }

		var achadas = new List<(Esfera E, SetDeEsferas S, double D)>();
		foreach (Esfera e in _esferas)
		{
			if (e.Zona.Hash != pl.Zone.Hash) continue;
			if (SetPorId(e.Set) is not { } s || !SetAtivo(s) || !VeOSet(pl, s)) continue;   // (2026-10-31, o pedido 195) so as dele

			// A ESFERA NA MAO DE ALGUEM ESTA ONDE A PESSOA ESTA (`OndeEstaAEsfera`): o verb media do ponto em que
			// ela foi pega, e passou a discordar do disco do radar no dia em que o disco nasceu.
			Vec2 onde = OndeEstaAEsfera(e);
			double dx = onde.X - pl.Pos.X, dy = onde.Y - pl.Pos.Y;
			achadas.Add((e, s, Math.Sqrt(dx * dx + dy * dy)));
		}

		if (achadas.Count == 0)
		{
			AvisarNegrasNoRadar(pl);
			bool viuNegra = SetNegroAtivo() && _negras.Any(e =>
				Espaco.EhEspaco(pl.Zone) ? e.Portador == 0 : e.Zona.Hash == pl.Zone.Hash || e.Portador == pl.Id);
			if (!viuNegra)
				Avisar(pl, "o radar varre o horizonte e não devolve nada. Nenhuma Esfera do Dragão "
						 + "ACORDADA neste mundo.");
			return;
		}

		Avisar(pl, $"-- radar: {achadas.Count} sinal(is) em {NomeDoPlaneta(pl.Zone.Name)} --");
		foreach ((Esfera e, SetDeEsferas s, double d) in achadas.OrderBy(a => a.D))
			Avisar(pl, $"  {Esferas.NomeDaEsfera(e.Numero)}: {d / ZoneCollision.TileSize:0} tiles "
					 + $"a {Rumo(pl.Pos, OndeEstaAEsfera(e))}"
					 + (e.Portador != 0 ? $" -- com {NomeDoCorpo(e.Portador)}" : "")
					 + (s.Eterno ? " [Namek]" : ""));
		AvisarNegrasNoRadar(pl);
	}

	/// <summary>O rumo em palavras. Um numero de coordenada nao ajuda ninguem a andar.</summary>
	private static string Rumo(Vec2 de, Vec2 pra)
	{
		float dx = pra.X - de.X, dy = pra.Y - de.Y;
		string v = dy < -16 ? "norte" : dy > 16 ? "sul" : "";
		string h = dx > 16 ? "leste" : dx < -16 ? "oeste" : "";
		return (v + h).Length == 0 ? "bem aqui" : v + h;
	}

	// =====================================================================
	// ERGUER, REFAZER E DERRUBAR A ESTATUA
	// =====================================================================
	/// <summary>
	/// **`Create_Dragon_Statue`** (namekian.dm:75-109) -- os dois portoes, e o segundo reusa a conquista.
	///
	/// ============================ O SEGUNDO PORTAO NAO E NOVO: E O `conq_owner_sig` ============================
	/// O DM pergunta `conq_owner_sig(pl) == signature` (PlanetConquest.dm:78) pra qualquer planeta que
	/// nao seja a Terra, e `Earth_Guardian == signature` pra ela. As duas perguntas ja existem neste
	/// port -- <see cref="DominioDaZona"/> e o livro de tronos --, e a instrucao da tarefa foi
	/// explicita: **reuse, nao invente um segundo eixo**.
	///
	/// (2026-10-13) A SKILL `MakeDragonballs` (`/datum/skill/rank/...`) ENTROU: ate aqui ela pendia da arvore racial
	/// Namek sem acender por caminho nenhum, e o portao era so RACA + CLASSE + territorio. Agora o `effector()` da
	/// arvore a acende pela MESMA pergunta de territorio (`AcendedoresDoPort.TemOndeErguer`), e o verb e o que ela
	/// da -- como no original, onde ele nasce no `after_learn()` da skill (`namekian.dm:40-49`).
	/// ======================================================================================================
	/// </summary>
	/// <summary>
	/// DEFEITO INJETADO (bancada `--v021teste`): a estatua volta a nao pedir a skill -- raca e classe bastam, e a
	/// `Make Dragon Statue` e uma compra que nao da nada. O jogo de antes.
	/// </summary>
	internal static bool EstatuaSemSkillDeTeste;

	private void ErguerEstatua(ServerPlayer pl, string arg)
	{
		bool namek = string.Equals(pl.Race, "Namekian", StringComparison.OrdinalIgnoreCase);
		bool cla = string.Equals(pl.Class, "Dragon clan", StringComparison.OrdinalIgnoreCase);

		if (!namek || !cla)
		{
			Avisar(pl, "apenas Namekuseijins do Clã do Dragão carregam o segredo das Esferas.");
			return;
		}
		// O SEGREDO SE APRENDE: e a skill `Make Dragon Statue` (2026-10-13 -- ver o cabecalho).
		if (pl.Livro?.Sabe(Jandirus.Core.Skills.AcendedoresDoPort.EstatuaDoDragao) != true && !EstatuaSemSkillDeTeste)
		{
			Avisar(pl, "você ainda não aprendeu a moldar a Estátua do Dragão: a habilidade Make Dragon Statue está na sua árvore racial (aba Skills).");
			return;
		}

		if (CorpoDaZona(pl.Zone) is not { } corpo)
		{ Avisar(pl, "não há um mundo aqui para ancorar um set de esferas."); return; }

		// ============================ NAO SE ANCORA UM SET NUM MUNDO QUE ESTA ACABANDO ============================
		// A ENTRADA do estado, e nao so o estado. O <see cref="EnterrarSetsDeMundosMortos"/> ja garante
		// que nao sobra set em cadaver -- mas garantir a saida sem guardar a entrada e o cego que este
		// repo nomeou: *"nascer DENTRO do estado nunca testa a ENTRADA nele"*.
		//
		// E o caminho e alcancavel, com prejuizo real: durante os cinco minutos de agonia (ou os vinte
		// do pavio lento) o planeta ainda esta de pe e o Namekuseijin ainda esta nele. Erguer ali gasta
		// o gesto e, com o argumento `supremo`, **2.000.000 de zeni** -- que o funil apagaria minutos
		// depois, corretamente e sem devolver nada.
		//
		// A pergunta e `ZonaCondenada` e nao `ZonaMorta` porque a pergunta aqui e OUTRA: o funil pergunta
		// *"este mundo acabou?"* e este portao pergunta *"este mundo esta acabando?"*. E a mesma que o
		// `ComecarDestruicao` e o tiro de ki ja fazem pra recusar quem mira num mundo ja condenado.
		// ======================================================================================================
		if (ZonaCondenada(pl.Zone))
		{
			Avisar(pl, $"o céu de {NomeDoPlaneta(corpo.Nome)} está se rasgando. Nenhuma estátua se ergue "
					 + "num mundo que está acabando.");
			return;
		}

		if (string.Equals(corpo.Nome, "Earth", StringComparison.OrdinalIgnoreCase))
		{
			// O GUARDIAO DA TERRA. O livro de tronos e por CONTA (ver `GameServer.Ranks.cs`), e por
			// isso a comparacao e por conta -- o DM compara `signature` porque la o cargo e por
			// personagem. Uma comparacao "assinatura contra conta" nunca casaria, e o Guardiao
			// legitimo levaria a recusa: e exatamente o defeito que a Fase 0 achou no set eterno do
			// DM (`blockid = Earth_Guardian` comparado contra `usr.key`).
			// (2026-10-26) e o PERSONAGEM no trono (o cargo passou a ser dele): o irmao de conta do Guardiao nao ergue a estatua
			if (!OcupaOTrono("guardian", pl))
			{
				Avisar(pl, "somente o Guardião da Terra pode erguer uma Estátua do Dragão na Terra.");
				return;
			}
		}
		else if (DominioDaZona(pl.Zone) is not { } d
				 || !string.Equals(d.Assinatura, pl.Assinatura, StringComparison.Ordinal))
		{
			Avisar(pl, "você só pode erguer uma Estátua do Dragão num planeta que dominou (bandeira de "
					 + "conquista) -- ou na Terra, se for o Guardião.");
			return;
		}

		if (_sets.Any(s => s.Zona.Hash == pl.Zone.Hash))
		{ Avisar(pl, $"já existe uma Estátua do Dragão em {NomeDoPlaneta(corpo.Nome)}."); return; }

		int id = ProximoIdDeSet();
		if (id < 0) { Avisar(pl, "não há mais lugar para um set de esferas neste mundo."); return; }

		bool emNamek = string.Equals(corpo.Nome, Esferas.PlanetaEterno, StringComparison.OrdinalIgnoreCase);
		bool emTerra = string.Equals(corpo.Nome, "Earth", StringComparison.OrdinalIgnoreCase);

		// ============================ (2026-10-22) O MENU DA ESTATUA ============================
		// O dono: *"e ao criar um set de esferas crie um menu bem intuitivo e bem feito pro jogador q criou o set escolher os desejos, a
		// quantidade, a força etc"*. A janela (`Client/JanelaDaEstatua.cs`) manda a configuracao no argumento (`ConfigDaEstatua`): o nome
		// (so fora da Terra e de Namek), os pedidos e os desejos desligados, e o supremo com a moeda. Ela e conferida AQUI, antes de
		// qualquer coisa subir ou ser cobrada -- e quem marcou o supremo e nao tem como paga-lo nao ergue: a estatua sem o desejo que ele
		// escolheu seria outra coisa do que ele pediu. O argumento de antes (`db_estatua supremo [recursos]`) continua valendo.
		// =========================================================================================
		ConfigDaEstatua? cfg = ConfigDaEstatua.Ler(arg);
		if (cfg != null && cfg.PorQueNaoServe(nomeLivre: !emNamek && !emTerra) is { } recusa) { Avisar(pl, recusa); return; }
		(string oQue, Jandirus.Core.Economia.Moeda moeda) = cfg != null
			? (cfg.Supremo.Length > 0 ? "supremo" : "",
			   cfg.Supremo == ConfigDaEstatua.SupremoEmRecursos ? Jandirus.Core.Economia.Moeda.Recursos : Jandirus.Core.Economia.Moeda.Zeni)
			: Jandirus.Core.Economia.Recurso.LerPedidoPago(arg);
		if (cfg != null && oQue.Length > 0 && !SupremoSemConferirOBolsoDeTeste
			&& SaldoNa(pl, moeda) < (moeda == Jandirus.Core.Economia.Moeda.Recursos
				? Jandirus.Core.Economia.Recurso.CustoEmRecursos(Desejos.PrecoDoSupremo) : Desejos.PrecoDoSupremo))
		{
			Avisar(pl, $"o desejo supremo custa {Jandirus.Core.Economia.Recurso.PrecoEscrito(Desejos.PrecoDoSupremo, moeda)} -- você tem "
					 + $"{CarteiraEscrita(pl)}. A estátua não subiu: desmarque o supremo no menu, ou junte o que falta.");
			return;
		}

		var s = new SetDeEsferas
		{
			Id = id,
			Ex = pl.Pos.X,
			Ey = pl.Pos.Y,
			CriadorSig = pl.Assinatura,
			CriadorConta = pl.Conta,
			CriadorNome = pl.Name,

			// `A.WishPower = BP` (namekian.dm:97) -- o BP do criador NA HORA. Ele nunca se atualiza
			// sozinho, e e de proposito: o set carrega o poder de quem o fez, e nao o de quem o usa.
			Poder = pl.Ficha.BP,
			Desejos = cfg?.Pedidos ?? 1,
			OffTime = Esferas.OffTimeDeJogador,
			Desligados = cfg == null ? [] : [.. cfg.Desligados.OrderBy(x => x, StringComparer.Ordinal)],

			// O ramo "Make it Default" do `Redo()` (:79-88) escolhe pelo PLANETA: em Namek, Porunga;
			// fora, Shenron. Aqui isso e o padrao de nascimento em vez de uma escolha de menu.
			// (2026-10-21) O dono: *"shenlong e so o dragao da terra"* -- o da Terra e o SHENLONG (a grafia dele), Namek sempre Porunga.
			// (2026-10-22) ...e fora delas, o nome que o criador escolheu no menu da estatua (`ConfigDaEstatua.NomeNoPlaneta`).
			NomeDoDragao = ConfigDaEstatua.NomeNoPlaneta(corpo.Nome, cfg?.Nome),
			TituloDoDragao = emNamek ? "O DRAGÃO DOS SONHOS" : "O DRAGÃO ETERNO",
			Dragao = emNamek ? "porunga" : "shenron",
			Folha = emNamek ? "namek" : "comum",
		};
		s.PorZona(pl.Zone);
		_sets.Add(s);

		// ============================ O DESEJO SUPREMO, COMPRADO NA HORA DE ERGUER ============================
		// `namekian.dm:101-109`: se o criador tiver `SW_WISH_PRICE` (2.000.000 zeni), um alerta oferece
		// GRAVAR o "Strongest in the Universe" nestas esferas. E a UNICA porta desse desejo no Shenron
		// comum -- ele nao sai da escada de poder, sai do bolso.
		//
		// O ALERTA VIROU ARGUMENTO (`db_estatua supremo`), como o resto do sistema. E ele e explicito de
		// proposito: dois milhoes de zeni cobrados por um alerta que o jogador nao pediu seriam um
		// pedagio, e o DM ao menos perguntava.
		// ================================================================================================
		//
		// EM ZENI OU, PELO DOBRO, EM RECURSOS (dono, 2026-10-10: *"a estatua SUPREMA [...] mude pra aceitarem
		// resource"*): a moeda e a ultima palavra do argumento (`db_estatua supremo recursos`), e quem cobra e o
		// contrato -- sem saldo NAQUELA moeda a estatua sobe sem o desejo, como sempre subiu.
		// (2026-10-22) o pedido e a moeda ja sairam da configuracao (ou do argumento de antes), la em cima
		if (string.Equals(oQue, "supremo", StringComparison.OrdinalIgnoreCase))
		{
			if (CobrarOuExplicar(pl, Desejos.PrecoDoSupremo, moeda, "gravar o desejo supremo"))
			{
				s.TemSupremo = true;
				Persistir(pl);
				Avisar(pl, $"você grava o desejo O MAIS FORTE DO UNIVERSO nestas esferas por "
						 + $"{Jandirus.Core.Economia.Recurso.PrecoEscrito(Desejos.PrecoDoSupremo, moeda)}.");
			}
			else Avisar(pl, "A estátua sobe sem ele.");
		}
		else if (pl.Ficha.Zeni >= Desejos.PrecoDoSupremo
				 || pl.Ficha.Recursos >= Jandirus.Core.Economia.Recurso.CustoEmRecursos(Desejos.PrecoDoSupremo))
			Avisar(pl, $"você tem como gravar O MAIS FORTE DO UNIVERSO nestas esferas "
					 + $"({Jandirus.Core.Economia.Recurso.DoisPrecos(Desejos.PrecoDoSupremo)}). Derrube a estátua e "
					 + "erga de novo gravando o SUPREMO se quiser.");

		// ============================ **E AQUI ELE CRIA AS SETE** ============================
		// O DM **nao faz isto** (namekian.dm:95-100 monta a estatua e para), e o resultado e que uma
		// estatua recem-erguida fica sem esferas ate o criador descobrir sozinho o verb `Redo`. E um
		// buraco, e nao uma decisao: o proprio `Redo` chama `RecreateBalls()` na ultima linha.
		// ================================================================================
		RefazerAsEsferas(s);

		AnunciarNoMundo($"{pl.NomeVisto} ergue uma Estátua do Dragão em {NomeDoPlaneta(corpo.Nome)}. "
					  + "Sete esferas se espalham pelo mundo.");
		// (2026-10-22) o que o menu da estatua escolheu, dito a quem ergueu
		Avisar(pl, $"{s.NomeDoDragao}: {(s.Desejos == 1 ? "1 pedido" : $"{s.Desejos} pedidos")} por invocação, cada um com "
				 + $"{ConfigDaEstatua.PorcentagemDaForca(s.Desejos)} da força do set"
				 + (s.Desligados.Count > 0 ? $"; {s.Desligados.Count} desejo(s) desligado(s)." : "; todos os desejos ligados."));
		Avisar(pl, $"as sete esferas nascem APAGADAS e acordam em "
				 + $"{Esferas.SegundosDe(Esferas.EsperaDeNascimento) / 3600.0:0.#} h reais.");
		GD.Print($"[esferas] {pl.Name} ergueu o set {s.Etiqueta}");
	}

	/// <summary>
	/// O PROXIMO `BallID` LIVRE. O DM sorteia e re-sorteia ate nao colidir (:142-151); aqui o
	/// primeiro livre serve igual e nao tem laco de rejeicao.
	/// </summary>
	private int ProximoIdDeSet()
	{
		for (int i = 1; i <= 999; i++)
			if (!_sets.Any(s => s.Id == i)) return i;
		return -1;
	}

	/// <summary>
	/// `Redo()` (:59-89), a parte que sobrevive sem menu modal: quantos desejos, e o poder relido.
	///
	/// O DM abre seis `input()` seguidos (desejos, nome, titulo, dois icones, um alerta). Aqui o canal
	/// de verbos tem um argumento, e a escolha e a mesma da conquista: **o que era caixa de dialogo
	/// virou ARGUMENTO**. O upload de icone custom nao tem porta neste port -- esta na
	/// <see cref="Esferas.OqueFalta"/> em vez de fingido.
	/// </summary>
	private void RefazerOSet(ServerPlayer pl, string arg)
	{
		// (2026-10-31, o pedido 195) a estatua e o set do SERVIDOR (o que nao e copia); com as esferas por jogador, refazer fica desligado
		SetDeEsferas? s = _sets.Find(x => x.Zona.Hash == pl.Zone.Hash && !EhCopia(x));
		if (s == null) { Avisar(pl, "não há Estátua do Dragão neste mundo."); return; }
		if (_esferasPorJogador && !RefazerComAsCopiasDeTeste) { Avisar(pl, FraseDoRefazerDesligado); return; }
		if (s.Eterno) { Avisar(pl, "a estátua ancestral não responde a você."); return; }
		if (!string.Equals(s.CriadorSig, pl.Assinatura, StringComparison.Ordinal))
		{ Avisar(pl, "só quem ergueu a estátua pode reconfigurá-la."); return; }

		// (2026-10-22) O MENU DA ESTATUA refaz com a configuracao inteira (o nome, os pedidos, os desejos); o numero solto de antes so muda
		// os pedidos. O supremo nao se compra aqui: ele so se grava ao erguer, como no DM.
		ConfigDaEstatua? cfg = ConfigDaEstatua.Ler(arg);
		int quantos = 0;
		if (cfg == null && !int.TryParse(arg.Trim(), out quantos))
		{
			Avisar(pl, $"a estátua concede {s.Desejos} pedido(s) por invocação. Pra mudar, abra o menu do "
					 + "dragão (aba World, \"Ver os desejos\") e use \"Configurar o dragão\" -- MAIS PEDIDOS DEIXA CADA "
					 + "UM MAIS FRACO.");
			return;
		}
		string planeta = CorpoDaZona(pl.Zone)?.Nome ?? "";
		if (cfg != null)
		{
			if (cfg.PorQueNaoServe(nomeLivre: !ConfigDaEstatua.NomeFixoEm(planeta)) is { } recusa) { Avisar(pl, recusa); return; }
			quantos = cfg.Pedidos;
		}

		// ============================ REFAZER COM O DRAGAO DE PE O MANDA EMBORA ============================
		// `RecreateBalls()` APAGA as sete (`for(var/obj/DB/A) if(A.BallID == BallID) del(A)`, `Dragonballs.dm:103-106`),
		// e a lista de desejos e um proc DA ESFERA (`obj/DB/proc/GenerateWishList`, `WishTable.dm:114-119`): apagada
		// a esfera, a invocacao que rodava nela morre junto. Aqui o `RefazerAsEsferas` zera a conta de pedidos e a
		// invocacao ficava de pe -- quem invocou voltava a pedir, o criador refazia de novo, e um unico dragao dava
		// pedidos sem fim (50 milhoes de zeni de cada vez). Sem as esferas nao ha dragao.
		// ===================================================================================================
		if (!RefazerComODragaoDePeDeTeste && _invocacoes.ContainsKey(s.Id))
			FecharAInvocacao(s.Id, $"as esferas foram refeitas, e {s.NomeDoDragao} some no céu.");

		// `max(min(input,3),1)` (:65). Um a tres, e o teto e o que separa Shenron de Porunga.
		s.Desejos = Math.Clamp(quantos, 1, 3);
		if (cfg != null)
		{
			s.NomeDoDragao = ConfigDaEstatua.NomeNoPlaneta(planeta, cfg.Nome);
			s.Desligados = [.. cfg.Desligados.OrderBy(x => x, StringComparer.Ordinal)];
		}
		s.Poder = pl.Ficha.BP;
		RefazerAsEsferas(s);
		SalvarEsferas();

		Avisar(pl, $"a estátua agora concede {s.Desejos} pedido(s) por invocação, com o seu poder atual. "
				 + "As sete se espalharam de novo.");
		if (cfg != null)
			Avisar(pl, $"{s.NomeDoDragao}: cada pedido com {ConfigDaEstatua.PorcentagemDaForca(s.Desejos)} da força do set"
					 + (s.Desligados.Count > 0 ? $"; {s.Desligados.Count} desejo(s) desligado(s)." : "; todos os desejos ligados."));
	}

	/// <summary>
	/// (2026-10-22) A CONFIGURACAO DE AGORA DESTE SET, como o menu da estatua a le -- a linha "Configurar o dragão" da janela de desejos.
	/// </summary>
	internal static ConfigDaEstatua ConfigDoSet(SetDeEsferas s)
	{
		var c = new ConfigDaEstatua { Nome = s.NomeDoDragao, Pedidos = s.Desejos, SupremoGravado = s.TemSupremo };
		foreach (string id in s.Desligados) c.Desligados.Add(id);
		return c;
	}

	/// <summary>
	/// (2026-10-22) DEFEITO INJETADO (`--desejoteste`): o menu da estatua deixa erguer com o supremo marcado e sem como paga-lo -- a estatua
	/// sobe sem o desejo que o criador escolheu, o jogo de antes. Falso em jogo, sempre.
	/// </summary>
	internal static bool SupremoSemConferirOBolsoDeTeste;

	/// <summary>
	/// `Revive_Set()` (:90-101) -- so o criador, e so vivo. E a UNICA volta de um set inerte. (2026-10-19) E A ESTATUA QUE PERDEU O CRIADOR
	/// (apagado ou reencarnado -- `GameServer.VagaReciclada.cs`) e despertada por OUTRO Namekuseijin do Cla do Dragao, que vira o criador
	/// dela (o dono: *"precisando de outro namek clan dragao pra reviver as esferas nesse planeta"*).
	/// </summary>
	private void ReviverOSet(ServerPlayer pl)
	{
		// (2026-10-31, o pedido 195) a estatua do SERVIDOR -- as copias de cada jogador seguem a inercia e o criador dela
		SetDeEsferas? s = _sets.Find(x => x.Zona.Hash == pl.Zone.Hash && !EhCopia(x));
		if (s == null) { Avisar(pl, "não há Estátua do Dragão neste mundo."); return; }
		bool semCriador = EstatuaSemCriador(s);
		if (semCriador && !DoClaDoDragao(pl))
		{ Avisar(pl, "quem ergueu esta estátua deixou de existir: só um Namekuseijin do Clã do Dragão a desperta."); return; }
		if (!semCriador && !string.Equals(s.CriadorSig, pl.Assinatura, StringComparison.Ordinal))
		{ Avisar(pl, "só quem ergueu a estátua pode despertá-la."); return; }
		if (pl.Ficha.dead) { Avisar(pl, "um morto não desperta nada."); return; }

		if (semCriador) AdotarAEstatua(s, pl);
		s.Inerte = false;
		if (_esferas.Count(e => e.Set == s.Id) < Esferas.Total) RefazerAsEsferas(s);
		SalvarEsferas();
		MandarEsferas(pl.Zone);
		Avisar(pl, "a estátua volta a brilhar. As esferas despertam.");
	}

	/// <summary>
	/// A ESTATUA DO DRAGAO AO ALCANCE DA MAO deste jogador, ou nula. Um lugar so pra quem derruba e pro menu
	/// do dragao, que so oferece "Derrubar a estatua" a quem o verbo atenderia.
	/// </summary>
	private SetDeEsferas? EstatuaAoAlcance(ServerPlayer pl) => _sets.Find(x => x.Zona.Hash == pl.Zone.Hash && !EhCopia(x)   // (o pedido 195) a do servidor
		&& Math.Abs(x.Ex - pl.Pos.X) <= AlcanceDeUso && Math.Abs(x.Ey - pl.Pos.Y) <= AlcanceDeUso);

	/// <summary>
	/// `Destroy_Statue()` (:50-58) -- **QUALQUER UM em view(1)**, sem requisito de poder.
	///
	/// Isto e do original e o `desc` da estatua promete ("Anyone can destroy it.", :30). Fica como
	/// esta: mudar seria design novo, e a defesa que o DM oferece e a mesma de tudo neste jogo --
	/// estar la. O set ETERNO tem o override (:388-391) e nao cai.
	/// </summary>
	private void DerrubarAEstatua(ServerPlayer pl, string arg)
	{
		SetDeEsferas? s = EstatuaAoAlcance(pl);

		if (s == null) { Avisar(pl, "não há Estátua do Dragão ao seu alcance."); return; }
		if (s.Eterno) { Avisar(pl, "uma proteção ancestral impede que a estátua seja destruída."); return; }

		if (!Jandirus.Core.Lingua.PalavrasDeComando.E(arg, "sim"))   // o "sim" ou o "yes" (`PalavrasDeComando`)
		{
			Avisar(pl, "derrubar a estátua APAGA as sete esferas deste mundo, para sempre. "
					 + "Confirme no menu do dragão (aba World, \"Derrubar a estátua\").");
			return;
		}

		ZoneKey zona = s.Zona;
		// (2026-12-06, o pedido 302) AS COPIAS DE CADA JOGADOR CAEM NA HORA, junto com a estatua: a espera do tique das esferas deixava as
		// sete de cada um na tela (o pacote daqui ainda as levava) ate outro pacote chegar.
		foreach (SetDeEsferas copia in _sets.Where(x => EhCopia(x) && x.Base == s.Id).ToList()) ApagarACopia(copia);
		_esferas.RemoveAll(e => e.Set == s.Id);
		_sets.Remove(s);
		FecharAInvocacao(s.Id, "");
		SalvarEsferas();
		MandarEsferas(zona);

		AnunciarNoMundo($"{pl.NomeVisto} destrói a Estátua do Dragão de {NomeDoPlaneta(s.ZonaNome)}. "
					  + "As sete esferas viram pó.");
		GD.Print($"[esferas] {pl.Name} ({pl.Conta}) destruiu a estatua de {s.ZonaNome}");
	}

	// =====================================================================
	// REDE
	// =====================================================================
	/// <summary>
	/// Manda as esferas, as estatuas e o dragao de uma zona pra quem esta nela. So quando muda.
	///
	/// ============================ O NOME **NAO** VIAJA, E ISSO E UMA DECISAO ============================
	/// A primeira versao mandava um `nome` por coisa ("Estatua do Dragao de Fulano", "Esfera de 4
	/// estrelas") -- e **nada no cliente lia**. Nao ha tooltip de `Node2D`, nao ha menu da tecla E
	/// apontando pra esfera, nao ha rotulo flutuante: era um campo de rede escrito pra ninguem.
	///
	/// Esse e o defeito que este repo mais paga (dado extraido sem consumidor, 8+ vezes), e a correcao
	/// e tirar e nao inventar um leitor. Quem responde "o que e isto" ja existe e e melhor: `db_ver`
	/// da a estatua inteira (dono, poder, prazo, pedidos) e `db_pegar` nomeia a esfera na hora em que
	/// ela vai pra mao. No dia em que houver um rotulo no mundo, o campo volta -- com leitor.
	/// ==============================================================================================
	/// </summary>
	private void MandarEsferas(ZoneKey zona)
	{
		// (2026-10-31, o pedido 195) COM AS ESFERAS POR JOGADOR O PACOTE E DE CADA UM: as esferas e o dragao da copia dele, e nao os das
		// copias dos outros (`OQueAZonaMostra`). Sem o modo, um pacote pra zona inteira, como sempre.
		if (_esferasPorJogador)
		{
			foreach (ServerPlayer pl in _players.Values)
			{
				if (pl.Zone.Hash != zona.Hash || pl.Peer is not { } dele) continue;
				LiteNetLib.Utils.NetDataWriter so = PacoteDasEsferas(zona, pl);
				EscutaDoFioDasEsferas?.Add((pl.Id, so.CopyData()));
				dele.Send(so, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
			}
			return;
		}

		LiteNetLib.Utils.NetDataWriter w = PacoteDasEsferas(zona, null);
		foreach (ServerPlayer pl in _players.Values)
		{
			if (pl.Zone.Hash != zona.Hash || pl.Peer is not { } tela) continue;

			// A BANCADA LE O FIO AQUI, por destinatario e so de quem tem dono na tela: o que se quer saber e o
			// que CHEGOU pra alguem, e um corpo sem `Peer` nao recebe nada. `CopyData` porque o writer e o mesmo
			// pra zona inteira. Nula em jogo: uma comparacao contra null por envio.
			EscutaDoFioDasEsferas?.Add((pl.Id, w.CopyData()));
			tela.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
	}

	/// <summary>
	/// (2026-10-31, o pedido 195) O QUE A ZONA MOSTRA A QUEM ESTA NELA: as estatuas (as do servidor), as esferas no chao e os dragoes de pe.
	/// Com as esferas por jogador, so as da copia de <paramref name="quem"/> (nulo = o pacote de todos, sem o modo: so os sets do servidor).
	/// </summary>
	internal (List<SetDeEsferas> Estatuas, List<Esfera> NoChao, List<Invocacao> Dragoes) OQueAZonaMostra(ZoneKey zona, ServerPlayer? quem)
	{
		bool Mostra(SetDeEsferas s) => quem == null ? !EhCopia(s) : VeOSet(quem, s);
		List<SetDeEsferas> estatuas = [.. _sets.Where(s => s.Zona.Hash == zona.Hash && !EhCopia(s))];
		List<Esfera> noChao = [.. EsferasNoChaoDe(zona).Where(e => SetPorId(e.Set) is not { } s || Mostra(s))];
		List<Invocacao> dragoes = [.. _invocacoes.Values.Where(
			i => SetPorId(i.Set) is { } s && s.Zona.Hash == zona.Hash && s.Id != EsferasNegras.IdDoSet && Mostra(s))];
		return (estatuas, noChao, dragoes);
	}

	/// <summary>O pacote `S2C.Esferas` de uma zona, pra todos (<paramref name="quem"/> nulo) ou pra um so (as esferas por jogador).</summary>
	private LiteNetLib.Utils.NetDataWriter PacoteDasEsferas(ZoneKey zona, ServerPlayer? quem)
	{
		var w = Protocol.Begin(Protocol.S2C.Esferas);

		(List<SetDeEsferas> setsDaqui, List<Esfera> noChao, List<Invocacao> dragoes) = OQueAZonaMostra(zona, quem);
		List<EsferaNegra> negrasAqui = [.. _negras.Where(e => e.Portador == 0 && !e.PrecisaAssentar && e.Zona.Hash == zona.Hash)];
		bool dragaoNegro = _invocacoes.ContainsKey(EsferasNegras.IdDoSet) && _zonaDoDragaoNegro.Hash == zona.Hash;

		w.Put((ushort)(setsDaqui.Count + noChao.Count + dragoes.Count + negrasAqui.Count + (dragaoNegro ? 1 : 0)));

		foreach (SetDeEsferas s in setsDaqui)
		{
			w.Put(s.Id * 10);                       // ver `IdNaTela`
			w.Put((byte)Protocol.CoisaDeEsfera.Estatua);
			w.Put((byte)0);
			w.Put(s.Ex);
			w.Put(s.Ey);
			// (o pedido 195) a estatua se desenha acesa ou apagada pelo set de QUEM OLHA: a copia dele, com o modo
			w.Put(!SetAtivo(quem != null && CopiaDe(quem, s) is { } copia ? copia : s));
			w.Put("estatua");
		}

		foreach (Esfera e in noChao)
		{
			SetDeEsferas? s = SetPorId(e.Set);
			w.Put(e.Set * 10 + e.Numero);           // ver `IdNaTela`
			w.Put((byte)Protocol.CoisaDeEsfera.Esfera);
			w.Put((byte)e.Numero);
			w.Put(e.X);
			w.Put(e.Y);
			w.Put(s == null || !SetAtivo(s));
			w.Put(s?.Folha ?? "comum");
		}

		foreach (EsferaNegra n in negrasAqui) EscreverUmaNegra(w, n);
		if (dragaoNegro) EscreverODragaoNegro(w);

		foreach (Invocacao i in dragoes)
		{
			SetDeEsferas? s = SetPorId(i.Set);
			w.Put(i.Set * 10 + 8);                  // ver `IdNaTela`
			w.Put((byte)Protocol.CoisaDeEsfera.Dragao);
			w.Put((byte)0);
			w.Put(i.Onde.X);
			w.Put(i.Onde.Y);
			w.Put(false);
			w.Put(s?.Dragao ?? "shenron");
		}
		return w;
	}

	/// <summary>
	/// ============================ POR QUE O ID DA TELA E `set*10 + n` ============================
	/// O cliente nomeia o node com o id (`"Esfera" + id`), como ja faz com a obra. Set e numero sao
	/// dois contadores independentes -- a esfera 3 do set 1 e a estatua do set 3 colidiriam num id
	/// simples, e uma apagaria a outra. Multiplicar o set por dez abre uma faixa de dez por set:
	/// 0 = estatua, 1..7 = esferas, 8 = o dragao. E cabe folgado: `BallID` vai ate 999.
	/// ======================================================================================
	/// </summary>
	private void MandarEsferasPorHash(ulong hash)
	{
		foreach (ServerPlayer pl in _players.Values)
			if (pl.Zone.Hash == hash) { MandarEsferas(pl.Zone); return; }
	}

	/// <summary>Uma linha pra todo mundo. Mesmo canal do `AnunciarNoMundo`; a escuta e da bancada.</summary>
	private void AnunciarEsferas(string texto)
	{
		if (texto.Length == 0) return;
		EscutaDasEsferas?.Add(texto);
		AnunciarNoMundo(texto);
	}

	// =====================================================================
	// OS VERBOS
	// =====================================================================
	/// <summary>
	/// O CANAL DAS ESFERAS. Prefixo proprio (`db_`) e arquivo proprio pelo mesmo motivo do banco e da
	/// conquista: e um sistema inteiro com estado compartilhado (sets, esferas, invocacoes) e nao meia
	/// duzia de `case` soltos no funil dos verbos.
	/// </summary>
	private bool ComandoDeEsferas(ServerPlayer pl, string cmd, string arg)
	{
		switch (cmd)
		{
			case "db_ver": VerAsEsferas(pl); return true;
			case "db_radar": UsarORadar(pl); return true;
			case "db_pegar": PegarEsfera(pl); return true;
			case "db_largar": LargarEsferas(pl); return true;
			case "db_invocar": InvocarODragao(pl); return true;

			// OS TRES QUE A JANELA DE DESEJOS MANDA acertam as janelas NA HORA, sem esperar o tique: quem
			// pediu ve a contagem cair (ou a janela fechar, se o dragao foi embora) no mesmo instante. So
			// sai pacote pra quem a janela mudou -- ver `SincronizarOsMenusDoDragao`.
			case "db_desejar": PedirDesejo(pl, arg); SincronizarOsMenusDoDragao(); return true;
			case "db_estatua": ErguerEstatua(pl, arg); return true;
			case "db_refazer": RefazerOSet(pl, arg); SincronizarOsMenusDoDragao(); return true;
			case "db_reviver": ReviverOSet(pl); return true;
			case "db_derrubar": DerrubarAEstatua(pl, arg); SincronizarOsMenusDoDragao(); return true;

			// A JANELA: abrir, abrir numa linha, e avisar que fechou. Ver `GameServer.MenuDoDragao.cs`.
			case "db_menu": PedirOMenuDoDragao(pl, arg); return true;
			default: return false;
		}
	}

	/// <summary>O estado das esferas daqui, em texto. E o que substitui os `desc` do DM.</summary>
	private void VerAsEsferas(ServerPlayer pl)
	{
		// (2026-10-31, o pedido 195) a COPIA dele, com as esferas por jogador (ou o set do servidor, se ela ainda nao nasceu)
		SetDeEsferas? s = _sets.Find(x => x.Zona.Hash == pl.Zone.Hash && VeOSet(pl, x)) ?? _sets.Find(x => x.Zona.Hash == pl.Zone.Hash && !EhCopia(x));
		if (s == null)
		{
			Avisar(pl, "não há Estátua do Dragão neste mundo -- e sem estátua não há esferas.");
			Avisar(pl, "  só um Namekuseijin do Clã do Dragão ergue uma, e só num mundo que ele domine "
					 + "(ou na Terra, se for o Guardião).");
			return;
		}

		Avisar(pl, $"-- {s.NomeDoDragao}, {s.TituloDoDragao} --");
		// A FRASE DO ETERNO DIZIA "e nunca morre de vez", E ISSO VIROU MENTIRA no dia em que o planeta
		// passou a levar o set junto. Texto de jogador que promete o que o codigo nao cumpre e a pior
		// especie de dado sem consumidor: o jogador CONSOME, e planeja em cima.
		Avisar(pl, s.Eterno
			? "  a estátua ancestral de Namek: não se destrói e não se reconfigura -- mas ela acaba "
			  + "com o mundo que a guarda, e só volta se ele voltar."
			: $"  erguida por {s.CriadorNome}.");
		Avisar(pl, $"  pedidos por invocação: {s.Desejos}"
				 + (EhSetDeJogador(s) ? $", cada um com {ConfigDaEstatua.PorcentagemDaForca(s.Desejos)} da força do set" : "")
				 + $" (já usados nesta ativação: {s.Pedidos})");
		// (2026-10-22) o que o criador desligou no menu da estatua
		if (s.Desligados.Count > 0)
			Avisar(pl, "  desligados por quem ergueu: "
					 + string.Join(", ", s.Desligados.Select(id => Desejos.Todos.FirstOrDefault(d => d.Id == id)?.Nome ?? id)));
		Avisar(pl, $"  poder do set: {s.Poder:N0}");

		if (s.Inerte) Avisar(pl, EstatuaSemCriador(s)
			? "  INERTES: quem as criou deixou de existir -- um Namekuseijin do Clã do Dragão pode despertá-las."
			: "  INERTES: só quem as criou pode despertá-las.");
		else if (TempoDoMundo < s.AtivoEm)
			Avisar(pl, $"  apagadas -- acordam em {(s.AtivoEm - TempoDoMundo) / 3600.0:0.#} h real(is).");
		else Avisar(pl, "  ACORDADAS. Reúna as sete e invoque.");

		int comigo = _esferas.Count(e => e.Set == s.Id && e.Portador == pl.Id);
		Avisar(pl, $"  com você: {comigo}/{Esferas.Total}"
				 + (_invocacoes.ContainsKey(s.Id) ? $" | {s.NomeDoDragao} ESTÁ DE PÉ agora." : ""));
		// (2026-10-31, o pedido 195) a copia diz que e copia: o jogador sabe que ninguem mais caca estas sete
		if (EhCopia(s))
			Avisar(pl, "  ESFERAS POR JOGADOR: estas sete são só suas -- ninguém mais as vê nem as junta, e o dragão delas só você vê.");
	}
}
