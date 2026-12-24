using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// (2026-11-23, o pedido 242) A FILA DE NASCIMENTO: quando um grupo grande entra na tela, os corpos nascem POUCOS POR QUADRO, o mais perto
/// primeiro, em vez de todos no quadro do retrato. O dono, a pergunta *"Faco a fila de nascimento (montar poucos corpos por quadro quando
/// um grupo grande entra na tela)?"*: *"Sim, fazer"*.
///
/// ============================ O QUE ERA ============================
/// Todo corpo que o retrato do servidor mostrava pela primeira vez nascia DENTRO da chamada do retrato (`AoReceberSnapshot`): os filhos
/// dele, a entrada na arvore, a roupa. Cada um custa perto de 0,8 ms de script no quadro em que nasce (medido na bancada
/// `--diagestouro --avulsos` em 2026-11-23, depois dos pedidos 240 e 241, com o monitor a 120 Hz e o quadro parado em 8,3 ms): ate seis
/// cabem no quadro; oito levam 9,8 a 10,3 ms; dezoito, 18,4 a 20,5. E o servidor manda a zona inteira a cada tique, trinta vezes por
/// segundo (`GameServer.Snapshot.cs`): quem troca de planeta recebe de 40 a 70 corpos de uma vez, e todos nasciam no mesmo quadro.
///
/// ============================ A REGRA ============================
/// "RETRATO" aqui e uma chamada do `AoReceberSnapshot`: uma PARTE do que o servidor manda num tique (a zona sai em partes que cabem no
/// pacote, de 35 a 85 corpos por parte conforme o pacote, e o habitante longe de todo jogador so vai no tique em que pensa).
///   * O RETRATO QUE TRAZ ATE <see cref="NascimentosPorQuadro"/> CORPOS SEM BONECO, sem fila andando: nascem todos dentro da chamada, na
///     ordem do retrato, como sempre. E o caso de todo dia (o habitante que chega, o vilao, dois ou tres capangas) -- pra ele nada muda.
///   * O RETRATO QUE TRAZ MAIS, ou que chega com a fila ainda andando: os corpos sem boneco ESPERAM A VEZ (<see cref="_aNascer"/>: o ultimo
///     estado de cada um e a hora do retrato dele) e nascem no maximo <see cref="NascimentosPorQuadro"/> por quadro, O MAIS PERTO DO MEU
///     CORPO PRIMEIRO (empate: o menor id). Quem da a vez e o <see cref="NascerDaFila"/>, chamado no fim de cada retrato e em todo
///     `_Process` do mundo, com uma conta so por quadro. Dezoito corpos levam cinco quadros; a zona de 70, dezoito -- e os ultimos sao os
///     de mais longe, fora da tela.
///   * ENQUANTO ESPERA, o corpo nao existe pra tela: nao ha node `Remoto{id}`, o `_remotos` nao o tem e a cauda do laco do retrato nao
///     roda pra ele. Cada retrato novo so troca o estado guardado -- ele nasce onde o servidor o mostrou POR ULTIMO, e nao onde estava
///     quando entrou na fila. O que chega por pacote proprio e fica guardado por id (a aparencia, a forma, a fera, a fusao, as feridas, o
///     nome) veste o corpo no nascimento, como ja vestia quem entrava na vista depois do pacote (`VestirCorpoInteiro`).
///   * QUEM SAI ANTES DE NASCER NAO NASCE (`AoSair`), e a troca de zona leva a fila junto, com a memoria de forma de quem esperava
///     (`EsvaziarRemotos`).
///   * O CORPO QUE SAI DA TELA ABRE UMA VAGA A MAIS NO QUADRO DELE (<see cref="AnotarSaida"/>). E pelo CADAVER: o servidor o apresenta no
///     mesmo tique em que tira o vivo (`GameServer.TirarOsNpcsMortos`, na ordem que existe pra a troca nao piscar), e numa morte em massa
///     o quinto cadaver em diante apareceria alguns quadros depois de o vivo sumir. Com a vaga, saem doze e entram doze no mesmo quadro,
///     como sempre; e os cadaveres que ja estavam no planeta em que eu chego esperam a vez como todo mundo -- ali ninguem saiu. A vaga
///     e do QUADRO: vale quando o aviso de saida e o retrato com o corpo novo chegam no mesmo quadro (o servidor os manda no mesmo
///     tique); se a rede os separar, os corpos novos esperam a vez como os de qualquer grupo. E ela nao passa pela troca de zona.
///
/// O QUE A REGRA NAO PEGA: um grupo de cinco a oito que a divisa entre duas partes do tique corta em dois pedacos de ate quatro nasce
/// inteiro no quadro, como antes -- sao dois retratos pequenos. Fica assim de proposito: a conta e por retrato porque ha bancadas que
/// poem corpos a mao, um por retrato e varios no mesmo quadro, e os leem na hora (`RoboDeBalao`, `RoboDeForma`).
///
/// POR QUE QUATRO: e o que cabe com folga. Na bancada (o binario do editor, mais lento que o exportado) seis corpos ainda cabem no quadro
/// de 120 Hz; quatro deixam um terco dele de folga, e num monitor de 60 Hz sobram dois tercos -- quem precisa da folga e a maquina mais
/// fraca que a do dono. Medido em 2026-11-23, nas corridas `sc1` a `sc3` da `--diagestouro --avulsos`: o quadro em que nascem quatro
/// corpos custa 4,7 a 5,1 ms de script (o quadro parado da bancada custa perto de 2) e fica em 8,0 a 8,6 ms de quadro inteiro, a volta
/// do monitor; o quadro em que os dezoito nasciam juntos, 15,7 a 15,9 ms de script e 19,2 a 19,5 de quadro inteiro.
///
/// POR QUE CONTAGEM, E NAO UM ORCAMENTO DE TEMPO: o tempo se ajustaria sozinho a maquina, mas faria o MESMO retrato nascer diferente de
/// um quadro pro outro, e as bancadas que poem corpos a mao perderiam o que as faz repetir. Com a contagem a regra e exata: retrato
/// pequeno, tudo como antes. O preco: a fila anda por QUADRO, e nao por segundo -- a 60 quadros por segundo sao 240 corpos por segundo, a
/// 30 sao 120 (a zona de 70 leva 0,3 e 0,6 s).
///
/// POR QUE O MAIS PERTO: porque um planeta cheio chega inteiro, na ordem em que o servidor guarda os corpos. Pela ordem do retrato quem
/// esta do meu lado podia ser o ultimo de setenta; pela distancia, quem nasce primeiro e quem eu vejo (e quem me bate, quem me carrega),
/// e o que nasce alguns quadros depois esta fora da tela.
///
/// O QUE SE PERDE, e so pra quem ainda espera: o que e EVENTO e nao estado -- o balao de uma fala (a linha continua no chat), a faisca e
/// a pose de um golpe, um gesto, a cena de uma transformacao (a forma em si fica guardada e veste o corpo quando ele nasce). E o que ja
/// acontecia com quem estava a um retrato de entrar na vista; a janela agora e de alguns quadros a mais, e so nos corpos de um grupo
/// grande que ainda nao nasceram. Lendo o servidor em 2026-11-23: nenhum fluxo que faz nascer mais de quatro corpos juntos (o torneio, a
/// tropa, as Forcas Ginyu, os viloes, os Cell Jr) manda um desses nos 0,2 s seguintes -- e o grupo de dezoito nasce inteiro em 0,08 s a
/// 60 quadros por segundo.
/// </summary>
public partial class World
{
	/// <summary>Quantos corpos nascem por quadro, no maximo, enquanto ha fila -- e ate quantos corpos sem boneco um retrato faz nascer na hora. Ver o cabecalho.</summary>
	public const int NascimentosPorQuadro = 4;

	/// <summary>
	/// BOTAO DE BANCADA (`--diagestouro --avulsos`): o teto que vale no lugar do <see cref="NascimentosPorQuadro"/>, lido pela propria regra
	/// (<see cref="TetoDoQuadro"/>). Negativo = o do jogo, sempre. `int.MaxValue` e o DEFEITO INJETADO, o jogo de antes: todo corpo nasce
	/// no retrato que o trouxe. Zero PARA a fila (ninguem nasce): e como a bancada segura corpos esperando, pra medir o que os tira de la.
	/// Com o botao posto as vagas de quem saiu nao contam: o teto e o do botao, exato.
	/// </summary>
	public static int TetoDeNascimentosDeTeste = -1;

	/// <summary>OS QUE ESPERAM A VEZ: por id, o ultimo estado que o servidor mostrou e a hora do retrato de onde ele veio (a que o `RemotePlayer.Receive` usa pra carimbar a amostra).</summary>
	private readonly Dictionary<int, (EntityState Estado, long ServidorMs)> _aNascer = [];

	/// <summary>
	/// (2026-12-22, o pedido 481) As folhas novas que um corpo pediu e que as outras threads ainda montam. Na fila, quem espera folha deixa a
	/// vez pro proximo: nascer antes da hora faria o quadro esperar por ela.
	/// </summary>
	private readonly Dictionary<int, System.Threading.Tasks.Task> _folhasNoAr = [];

	/// <summary>A lista de um estado so que a fila entrega ao <see cref="TratarEstados"/>. Reusada: um nascimento nao aloca lista.</summary>
	private readonly List<EntityState> _vezDeNascer = new(1);

	/// <summary>
	/// O quadro de processo da conta, quantos corpos ja nasceram nele (pela fila ou dentro de um retrato) e quantos SAIRAM da tela nele
	/// (<see cref="AnotarSaida"/>: cada um abre uma vaga).
	/// </summary>
	private ulong _quadroDosNascimentos = ulong.MaxValue;
	private int _nascidosNoQuadro, _saidasNoQuadro;

	/// <summary>Os ids dos corpos que nasceram desde a ultima linha de log -- ver <see cref="DizerOsNascidos"/>.</summary>
	private readonly List<int> _nascidosNaLeva = [];

	/// <summary>(bancada) Quantos corpos esperam a vez.</summary>
	public int NaFilaDeNascimentoDeTeste => _aNascer.Count;

	/// <summary>(bancada) Este id espera a vez?</summary>
	public bool EsperaAVezDeTeste(int id) => _aNascer.ContainsKey(id);

	/// <summary>(bancada) Quantos corpos remotos este mundo ja fez nascer. So sobe: a diferenca entre dois quadros e quantos nasceram entre eles, mesmo que outros tenham saido.</summary>
	public int NascimentosDeTeste { get; private set; }

	/// <summary>
	/// QUANTOS CORPOS PODEM NASCER NESTE QUADRO: o teto, mais uma vaga por corpo que saiu da tela nele. E o mesmo numero que diz ate quantos
	/// corpos sem boneco um retrato faz nascer na hora. (Quem chama acerta o quadro antes: <see cref="AcertarOQuadroDosNascimentos"/>.)
	/// </summary>
	private int TetoDoQuadro => TetoDeNascimentosDeTeste >= 0 ? TetoDeNascimentosDeTeste : NascimentosPorQuadro + _saidasNoQuadro;

	/// <summary>
	/// OS CORPOS SEM BONECO DESTE RETRATO ESPERAM A VEZ? Esperam se a fila ja esta andando -- quem chega no meio dela entra nela, e a conta
	/// por quadro continua valendo -- ou se o retrato traz mais corpos sem boneco do que cabem num quadro. Uma passada pelos estados antes
	/// do laco: uma consulta ao `_remotos` por corpo, a mesma que o laco faz logo depois. E antes, e nao dentro do laco, porque e ela que
	/// deixa o retrato pequeno nascer como sempre nasceu: na ordem do retrato, cada corpo antes da cauda do seguinte.
	/// </summary>
	private bool VaoPelaFila(List<EntityState> estados)
	{
		if (_aNascer.Count > 0) return true;
		AcertarOQuadroDosNascimentos();
		GameClient? cli = GameClient.Instance;
		int teto = TetoDoQuadro, semBoneco = 0;
		foreach (EntityState e in estados)
			// (2026-12-23, o pedido 481) quem chega sozinho com a roupa ainda sendo montada noutra thread tambem espera: nascer agora pararia o
			// quadro por ela (3,6 ms medidos). A vez dele chega no quadro em que a folha fica pronta, um ou dois depois.
			if ((cli == null || e.Id != cli.LocalId) && !_remotos.ContainsKey(e.Id) &&
				(++semBoneco > teto || _folhasNoAr.TryGetValue(e.Id, out var folhas) && !folhas.IsCompleted)) return true;
		return false;
	}

	/// <summary>
	/// Um corpo acabou de nascer (a linha do nascimento, no <see cref="TratarEstados"/>): entra na conta do quadro e na proxima linha de
	/// log. O quadro ja esta acertado: quem faz nascer e o retrato, depois do <see cref="VaoPelaFila"/>, ou a vez da fila.
	/// </summary>
	private void AnotarNascimento(int id)
	{
		_nascidosNoQuadro++;
		NascimentosDeTeste++;
		_nascidosNaLeva.Add(id);
	}

	/// <summary>Um corpo que estava na tela acabou de sair dela (o `AoSair`): abre uma vaga de nascimento neste quadro -- ver o cabecalho, o cadaver.</summary>
	private void AnotarSaida()
	{
		AcertarOQuadroDosNascimentos();
		_saidasNoQuadro++;
	}

	/// <summary>A conta de nascimentos e de saidas e POR QUADRO de processo: quadro novo, conta zerada. O retrato e o `_Process` do mundo dividem a mesma.</summary>
	private void AcertarOQuadroDosNascimentos()
	{
		ulong quadro = Engine.GetProcessFrames();
		if (quadro == _quadroDosNascimentos) return;
		(_quadroDosNascimentos, _nascidosNoQuadro, _saidasNoQuadro) = (quadro, 0, 0);
	}

	/// <summary>
	/// A VEZ DA FILA: enquanto houver quem espere e o quadro nao tiver chegado ao teto, nasce o mais perto do meu corpo (empate: o menor
	/// id), pelo mesmo laco do retrato, com o estado guardado e a hora do retrato dele. Sai da fila ANTES de nascer: se o nascimento
	/// estourar, o corpo nao fica preso na vez -- o retrato seguinte o traz de novo.
	///
	/// A busca do mais perto e uma passada pela fila a cada nascimento (no pior caso 70 distancias, quatro vezes por quadro): nao vale
	/// ordenar uma lista que muda a cada retrato. Sem corpo local (o mundo ainda montando) a distancia e a da origem, e a ordem tanto faz.
	/// </summary>
	private void NascerDaFila()
	{
		if (_aNascer.Count == 0) return;
		AcertarOQuadroDosNascimentos();
		Vector2 eu = _local?.Position ?? Vector2.Zero;
		while (_aNascer.Count > 0 && _nascidosNoQuadro < TetoDoQuadro)
		{
			int vez = 0;
			float menor = 0f;
			bool achou = false;
			foreach ((int id, (EntityState estado, long _)) in _aNascer)
			{
				if (_folhasNoAr.TryGetValue(id, out var folhas) && !folhas.IsCompleted) continue;
				float d = eu.DistanceSquaredTo(new Vector2(estado.Pos.X, estado.Pos.Y));
				if (!achou || d < menor || (d == menor && id < vez)) (vez, menor, achou) = (id, d, true);
			}
			if (!achou) return;   // os que faltam ainda esperam a roupa: a vez volta no quadro seguinte
			_folhasNoAr.Remove(vez);
			_aNascer.Remove(vez, out (EntityState Estado, long ServidorMs) guardado);
			_vezDeNascer.Clear();
			_vezDeNascer.Add(guardado.Estado);
			// O ESTOURO DE UM NASCIMENTO FICA NELE, como o de um pacote fica no pacote (`GameClient`, o tratador do `NetworkReceiveEvent`): sem
			// esta guarda um corpo que nao consegue nascer derrubaria o resto do `_Process` do mundo, ou o retrato de outro corpo, no quadro
			// em que a vez dele chegasse. E A TENTATIVA CONTA NO QUADRO: se todo nascimento estourar, sao quatro avisos por quadro, e nao um
			// por corpo da fila.
			try { TratarEstados(_vezDeNascer, guardado.ServidorMs, pelaFila: false); }
			catch (Exception ex)
			{
				_nascidosNoQuadro++;
				GD.PushWarning($"[world] o nascimento do corpo {vez} pela fila lancou {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
			}
		}
	}

	/// <summary>
	/// UMA LINHA DE LOG POR LEVA DE NASCIMENTOS, com o id de cada corpo (`... campo de visao: id 5, id 6, id 7` -- quem procura um corpo no
	/// log procura `id N`). Chamado depois de cada vez da fila: no fim do retrato e no `_Process` do mundo.
	///
	/// (2026-11-22, o pedido 241) Era uma linha por CORPO, de dentro do laco. NA BANCADA ela custava 0,44 a 1,08 ms por corpo no quadro da
	/// chegada de um grupo (medido na `--diagestouro --avulsos`: o binario de depuracao descarrega a saida a cada linha, e a saida da
	/// bancada e um arquivo) -- e era isso, e nao o jogo, uma parte grande do quadro que a bancada lia. No jogo exportado nao: um `print`
	/// custa 17 a 20 microssegundos por linha no molde de release (e 32 a 35 no de depuracao), medidos num projeto de medida, sem console e
	/// com o log em arquivo ligado. So ha um caso em que a linha atrasa: se o laco estourar no meio, os ids ja anotados saem na linha da
	/// leva seguinte.
	/// </summary>
	private void DizerOsNascidos()
	{
		if (_nascidosNaLeva.Count == 0) return;
		GD.Print($"[world] entrou no meu campo de visao: id {string.Join(", id ", _nascidosNaLeva)}");
		_nascidosNaLeva.Clear();
	}
}
