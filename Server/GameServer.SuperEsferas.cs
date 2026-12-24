using System.Text.Json;
using Godot;
using Jandirus.Core.Magic;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// UMA SUPER ESFERA -- uma linha do `pspace_superdb` do DM (ProceduralSpace.dm:54).
///
/// ============================ O QUE **NAO** ESTA AQUI E A POSICAO ============================
/// O DM guarda `list(num, sx, sy, x, y, held, owner_sig, owner_name)` -- oito campos, cinco deles de
/// lugar. Aqui ha tres: numero, quem e o nome de quem. A posicao sai de
/// <see cref="SuperEsferas.PosicaoDa"/>, funcao pura de (seed do universo, numero, ciclo), e o ciclo
/// e um inteiro unico pro set inteiro.
///
/// Isso resolve, com um numero, a tensao que a Fase 0 nomeou como o item 1 da especificacao: *"as
/// Super Esferas nao podem ser funcao pura da seed -- elas tem dono e mudam de lugar"*. Elas podem:
/// **o que tem dono e o CLAIM e o que muda de lugar e o CICLO**. Cliente e servidor chegam na mesma
/// posicao sem trocar mapa, e o unico dado autoritativo e a posse -- exatamente como um dominio de
/// conquista.
///
/// O CAMPO `held` DO DM **NAO FOI PORTADO**, e a Fase 0 mediu o porque: ele nunca e escrito como 1 em
/// lugar nenhum do codigo vivo (so zerado, em :1432 e :1450). Ele so podia valer 1 vindo de um
/// savefile ANTIGO, de quando a esfera era carregavel no inventario -- ou seja, e tolerancia de
/// leitura de save velho de OUTRO jogo, e nao mecanica. Portar seria portar um campo morto.
/// ========================================================================================
/// </summary>
public sealed class SuperEsfera
{
	/// <summary>1..7.</summary>
	public int Numero;

	/// <summary>
	/// A ASSINATURA de quem a reivindicou. Vazio = livre.
	///
	/// Por assinatura (personagem) e nao por conta, como o <see cref="Dominio.Assinatura"/> -- e a
	/// mesma pergunta que o DM faz (`E[7] = usr.signature`, :1539).
	/// </summary>
	public string Dono = "";

	/// <summary>O nome que a tela le. O livro guarda o ultimo conhecido, como o dominio.</summary>
	public string DonoNome = "";
}

/// <summary>Um canal de reivindicacao em pe -- `sdb_claim_channel` / `sdb_contest_channel`.</summary>
public sealed class DisputaDeSuper
{
	public int Numero;
	public int Quem;

	/// <summary>Segundos que faltam. Conta pra baixo no tique de SEGUNDO -- ver `TickDasSuperEsferas`.</summary>
	public double Faltam;

	/// <summary>Isto e uma tomada (havia dono) ou uma reivindicacao de esfera livre?</summary>
	public bool Tomada;

	/// <summary>Quem era o dono quando o canal abriu -- pra o recado e pra a guarda de corrida.</summary>
	public string DonoNoInicio = "";

	/// <summary>Pra o aviso de progresso sair de minuto em minuto, e nao trinta vezes por segundo.</summary>
	public double ProximoAviso;
}

/// <summary>
/// **AS SUPER ESFERAS DO DRAGAO EM JOGO** -- o registro, o radar dourado, o claim de 10 s e a disputa
/// de 5 min. Porte de `Code/Modules/Tech/ProceduralSpace.dm:1409-1728`.
///
/// ============================ ELE REUSA A CONQUISTA, E O PROPRIO DM MANDA REUSAR ============================
/// A instrucao da tarefa foi *"REUSE o que o port ja tem (a fase 0 apontou primos: conquista de
/// planeta, reputacao). Nao invente um segundo eixo para a mesma ideia"* -- e o original concorda com
/// ela por escrito: o `sdb_contest_channel` chama **`conq_notify_owner()`** (:1547), que e literalmente
/// a funcao de aviso da conquista de planetas.
///
/// Entao o recado ao dono aqui e o <see cref="RecadoAoDono"/> do `GameServer.Conquista.cs`, sem uma
/// linha nova: quem estiver online le na hora, quem estiver fora le no proximo login, e a fila vai pro
/// mesmo `conquista.json`. Uma segunda fila de recados seria um segundo eixo pra mesma ideia -- e a
/// primeira a divergir seria a que ninguem lembrasse de entregar no login.
/// =========================================================================================================
///
/// ============================ O DESEJO **NAO** ESTA AQUI: E A FASE 2 ============================
/// `Invocar_Super_Shenron` (:1578), a LINGUA DOS DEUSES (`godtongue_check`, WishTable.dm:37) e o
/// PROCURADOR (`Transferir_Super_Esferas`, :1651) ficam pra Fase 2. O ponto de plugue e
/// <see cref="ChamarOSuperShenron"/>, e o contrato esta escrito la.
/// ==========================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>As sete. Lista fixa -- nasce cheia e nunca muda de tamanho.</summary>
	private readonly List<SuperEsfera> _supers = [];

	/// <summary>
	/// **QUANTAS VEZES AS SETE JA FORAM CONSUMIDAS.** E o unico estado de posicao que existe.
	///
	/// `pspace_sdb_scatter()` (:1642) re-espalha depois de cada desejo; aqui re-espalhar e `+1`.
	/// </summary>
	private int _cicloDasSupers;

	/// <summary>(2026-12-10, o pedido 360) Ate quando o Super Shenlong descansa do ultimo desejo (segundos do <c>TempoDoMundo</c>;
	/// 0 = acordado). Vai pro disco no <c>LivroDasSupers</c>; a limpeza o zera.</summary>
	private double _supersDormemAte;

	/// <summary>O Super Shenlong ainda descansa do ultimo desejo?</summary>
	private bool SupersDescansam() => _supersDormemAte > TempoDoMundo;

	/// <summary>As horas reais que faltam pro descanso acabar (uma casa), pra recusa, a janela e o placar.</summary>
	private string HorasDoDescanso() => $"{Math.Max(0, _supersDormemAte - TempoDoMundo) / 3600.0:0.#}";

	/// <summary>Os canais em pe, por jogador. Um jogador so disputa uma esfera por vez.</summary>
	private readonly Dictionary<int, DisputaDeSuper> _disputasDeSuper = [];

	/// <summary>O que as Super disseram -- ligada so pela bancada.</summary>
	internal static List<string>? EscutaDasSupers;

	private string CaminhoDasSupers =>
		System.IO.Path.Combine(_store?.Pasta ?? ".", "superesferas.json");

	// =====================================================================
	// DISCO
	// =====================================================================
	private sealed class LivroDasSupers
	{
		/// <summary>PRIMEIRO CAMPO de proposito, como o carimbo do `LivroDeConquista`: um save antigo
		/// sem ele continua sendo JSON valido, e o ciclo cai em zero -- que e o universo recem-nascido.</summary>
		public int Ciclo;

		public List<SuperEsfera> Esferas = [];

		// ============================ A PROCURACAO VAI PRO DISCO, COMO NO DM ============================
		// O original persiste `sdb_benef_sig`/`sdb_benef_name` no savefile "Galaxy" (`:186-187`), e tem
		// que persistir: emprestar as sete e um ato do jogo, e um reinicio de servidor nao pode
		// transformar "emprestei" em "dei". O PEDIDO REGISTRADO vai junto pelo mesmo motivo -- ele e a
		// unica coisa que impede o falante de escolher.
		//
		// O que **nao** vai: as ofertas em aberto e a confirmacao do preco. Sao dialogos de sessao, com
		// prazo de um minuto -- e voltar do disco com uma pergunta de vida ou morte pendente seria pior
		// que perde-la.
		// ==========================================================================================
		public string BenefSig = "", BenefNome = "";
		public string Pedido = "", AlvoDoPedido = "";

		/// <summary>(2026-12-10, o pedido 360) O fim do descanso do Super Shenlong. No FIM de proposito: um save velho le 0 (acordado).</summary>
		public double DormemAte;
	}

	private void CarregarSupers()
	{
		// ============================ O ESTADO VOLTA A ZERO ANTES DA LEITURA ============================
		// Mesmo motivo (e mesmo defeito evitado) do `CarregarEsferas`: ele nasceu enchendo com `AddRange`
		// porque so rodava no boot, e a inscricao na LIMPEZA TOTAL o pos a rodar de novo com o mundo ja
		// carregado. Sem esta limpeza, as sete da memoria mais as sete do arquivo dariam CATORZE -- e o
		// saneador de baixo (`for n = 1..7`) nao pega isso: ele so acrescenta o que falta, nunca tira o
		// que sobrou de repetido.
		//
		// E OS QUATRO CAMPOS DA PROCURACAO ENTRAM AQUI, e nao so a lista: um arquivo AUSENTE tem que
		// significar "nao ha procuracao", e nao "fica o que estava na memoria". Ler um mundo sem
		// `superesferas.json` deixando a guarda de um estranho de pe seria a pior forma de heranca --
		// a que o `ChamarOSuperShenron` recusa pra sempre, porque o pedinte nao existe pra ficar online.
		// ==========================================================================================
		_supers.Clear();
		_cicloDasSupers = 0;
		_benefSig = _benefNome = _pedidoDoBenef = _alvoDoPedido = "";

		try
		{
			if (System.IO.File.Exists(CaminhoDasSupers))
			{
				LivroDasSupers? l = JsonSerializer.Deserialize<LivroDasSupers>(
					System.IO.File.ReadAllText(CaminhoDasSupers),
					new JsonSerializerOptions { IncludeFields = true });

				if (l != null)
				{
					_cicloDasSupers = l.Ciclo;
					_supers.AddRange(l.Esferas);
					_benefSig = l.BenefSig;
					_benefNome = l.BenefNome;
					_pedidoDoBenef = l.Pedido;
					_alvoDoPedido = l.AlvoDoPedido;
					_supersDormemAte = l.DormemAte;   // (2026-12-10, o pedido 360)
				}
			}
		}
		catch (Exception e) { GD.PushWarning($"[server] superesferas.json ilegivel: {e.Message}"); }

		// SANEAMENTO: sete, numeradas de 1 a 7, sem buraco e sem repetida. O registro do DM nasce
		// assim (`for(n=1 to 7)`, :1426) e nunca muda de tamanho; um save mutilado nao pode deixar o
		// jogo com seis -- ninguem completaria as sete e o sistema inteiro ficaria mudo, sem erro.
		for (int n = 1; n <= SuperEsferas.Total; n++)
			if (!_supers.Any(s => s.Numero == n)) _supers.Add(new SuperEsfera { Numero = n });
		_supers.RemoveAll(s => s.Numero < 1 || s.Numero > SuperEsferas.Total);

		// ============================ UM CARGO DIVINO ORFAO GRITA NO BOOT ============================
		// `LinguaDosDeuses.GlobaisDivinos` e a lista LITERAL do `divine_rank_now` (WishTable.dm:30-33), e
		// a traducao pra chave deste port e uma consulta a tabela de cargos. Um global que nao ache
		// cargo **nao quebra nada**: o cargo continua existindo, o jogador continua sendo Kaio do
		// Norte, e a lingua simplesmente nunca chega nele. Silencio perfeito.
		//
		// Por isso ele sai aqui, junto do resto do estado das Super Esferas -- e nao so na bancada. Ver o
		// mesmo argumento em `Esferas.OqueFalta`: divida que nao se mostra e divida que ninguem paga.
		// ========================================================================================
		string[] semCargo = [.. LinguaDosDeuses.GlobaisSemCargo];
		if (semCargo.Length > 0)
			GD.PushWarning($"[server] LINGUA DOS DEUSES: {semCargo.Length} cargo(s) divino(s) do DM nao "
						 + $"acham cargo neste port -- {string.Join(", ", semCargo)}. Quem os carregar "
						 + "NAO vai aprender a lingua, e nada mais vai avisar.");

		int livres = _supers.Count(s => s.Dono.Length == 0);
		GD.Print($"[server] super esferas: ciclo {_cicloDasSupers}, {livres}/{SuperEsferas.Total} livres"
			   + $" | lingua dos deuses: {LinguaDosDeuses.ChavesDivinas.Count()} cargos + sangue "
			   + string.Join("/", LinguaDosDeuses.RacasDivinas) + " + quem a aprende inteira");
		foreach (SuperEsfera s in _supers.OrderBy(s => s.Numero))
		{
			(int sx, int sy) = SuperEsferas.CelulaDa(SeedDoUniverso, s.Numero, _cicloDasSupers);
			GD.Print($"          #{s.Numero} em [{sx}:{sy}]"
				   + (s.Dono.Length > 0 ? $" -- de {s.DonoNome}" : ""));
		}

		SalvarSupers();
	}

	/// <summary>
	/// O PORTAO DA LIMPEZA VALE AQUI TAMBEM -- o argumento inteiro esta no `SalvarEsferas`, e ele e o
	/// mesmo: uma gravacao disparada de DENTRO do passo 3 (ou da passada equivalente da bancada, que roda
	/// com o `_store` ja de volta na pasta do dono) escreveria o mundo recem-nascido por cima do mundo
	/// que ainda esta la.
	/// </summary>
	private void SalvarSupers()
	{
		if (_store == null || _limpezaEmCurso) return;
		try
		{
			var l = new LivroDasSupers
			{
				Ciclo = _cicloDasSupers,
				Esferas = _supers,
				BenefSig = _benefSig,
				BenefNome = _benefNome,
				Pedido = _pedidoDoBenef,
				AlvoDoPedido = _alvoDoPedido,
				DormemAte = _supersDormemAte,   // (2026-12-10, o pedido 360)
			};
			string tmp = CaminhoDasSupers + ".tmp";
			System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(l,
				new JsonSerializerOptions { IncludeFields = true, WriteIndented = true }));
			System.IO.File.Move(tmp, CaminhoDasSupers, overwrite: true);
		}
		catch (Exception e) { GD.PushWarning($"[server] nao deu pra salvar superesferas.json: {e.Message}"); }
	}

	// =====================================================================
	// CONSULTA
	// =====================================================================
	/// <summary>Onde a esfera `n` esta AGORA. Funcao pura -- ver <see cref="SuperEsferas.PosicaoDa"/>.</summary>
	public Vec2 OndeEstaASuper(int numero) =>
		SuperEsferas.PosicaoDa(SeedDoUniverso, numero, _cicloDasSupers);

	/// <summary>`sdb_owned_count` (:1456) -- quantas esta assinatura tem. E o gate das sete.</summary>
	public int QuantasSupersTem(string assinatura) => assinatura.Length == 0
		? 0
		: _supers.Count(s => string.Equals(s.Dono, assinatura, StringComparison.Ordinal));

	// =====================================================================
	// O TIQUE
	// =====================================================================
	/// <summary>
	/// UMA VEZ POR SEGUNDO. Os canais andam e os que perderam as condicoes caem.
	///
	/// ============================ AS CINCO CONDICOES DE ABORTO SAO A DEFESA INTEIRA ============================
	/// O DM as repete nos dois canais (:1531-1535 e :1556-1559): o disputante sumiu (logout), morreu,
	/// nocauteou, a esfera perdeu o lugar, ou ele se afastou de <see cref="SuperEsferas.AlcanceDaDisputa"/>.
	///
	/// Elas sao a regra de defesa do jogo inteiro: **o dono nao precisa vencer o ladrao**. E por isso
	/// que elas nao viraram cinco `if` espalhados -- estao num lugar so, e o motivo da queda vai na
	/// mensagem, senao o defensor nunca saberia o que funcionou.
	/// =========================================================================================================
	/// </summary>
	private void TickDasSuperEsferas()
	{
		ConferirOsRadares();

		if (_disputasDeSuper.Count == 0) return;

		foreach ((int id, DisputaDeSuper d) in _disputasDeSuper.ToList())
		{
			ServerPlayer? quem = _players.GetValueOrDefault(id);
			SuperEsfera? alvo = _supers.Find(s => s.Numero == d.Numero);

			string queda = quem is not { Peer: not null } ? "o disputante saiu do mundo"
						 : quem.Ficha.dead ? "o disputante morreu"
						 : quem.Ficha.KO ? "o disputante caiu"
						 : alvo == null ? "a esfera saiu do registro"
						 : !Espaco.EhEspaco(quem.Zone) ? "o disputante deixou o espaço"
						 : (quem.Pos - OndeEstaASuper(d.Numero)).Length > SuperEsferas.AlcanceDaDisputa
							? "o disputante se afastou da esfera"
						 : "";

			// SEXTA CONDICAO, so na tomada (:1560-1562): o dono mudou no meio (admin, reset, outra
			// disputa). A disputa fica sem objeto e cai -- ela era contra AQUELE dono.
			if (queda.Length == 0 && d.Tomada && alvo != null
				&& !string.Equals(alvo.Dono, d.DonoNoInicio, StringComparison.Ordinal))
				queda = "a esfera trocou de dono no meio da disputa";

			if (queda.Length > 0)
			{
				_disputasDeSuper.Remove(id);
				if (quem != null) Avisar(quem, $"a disputa pela Super Esfera #{d.Numero} caiu: {queda}.");

				if (d.Tomada && d.DonoNoInicio.Length > 0)
					RecadoAoDono(d.DonoNoInicio,
						$"Sua Super Esfera #{d.Numero} está SEGURA -- a tentativa de tomá-la falhou ({queda}).");

				AnunciarSupers($"A disputa pela Super Esfera #{d.Numero} fracassou.");
				continue;
			}

			d.Faltam -= 1;

			if (d.Faltam > 0)
			{
				// O AVISO DE PROGRESSO. Cinco minutos de canal sem uma linha sao cinco minutos de tela
				// muda -- e e nesses cinco minutos que o dono tem que decidir se vem.
				if (d.Faltam <= d.ProximoAviso)
				{
					d.ProximoAviso -= SuperEsferas.SegundosEntreAvisos;
					Avisar(quem!, $"Super Esfera #{d.Numero}: faltam {d.Faltam:0} s.");
				}
				continue;
			}

			_disputasDeSuper.Remove(id);
			FecharADisputa(quem!, alvo!, d);
		}
	}

	/// <summary>O canal fechou: a esfera troca de mao. As duas vitorias passam por aqui.</summary>
	private void FecharADisputa(ServerPlayer quem, SuperEsfera alvo, DisputaDeSuper d)
	{
		// GUARDA CONTRA CORRIDA, literal do DM (:1538-1539): dois canais podem ter fechado no mesmo
		// segundo sobre a mesma esfera livre. Quem chegou primeiro fica.
		if (!d.Tomada && alvo.Dono.Length > 0)
		{
			Avisar(quem, $"tarde demais: a Super Esfera #{alvo.Numero} já é de {alvo.DonoNome}.");
			return;
		}

		string exDono = alvo.Dono, exNome = alvo.DonoNome;
		alvo.Dono = quem.Assinatura;
		alvo.DonoNome = quem.Name;
		SalvarSupers();

		// ============================ TOMAR A FORCA **QUEBRA A PROCURACAO** ============================
		// `:1571-1573` -- *"um claim tomado A FORCA quebra a transferencia pendente"*. E a quinta trava
		// contra o porta-voz infiel: sem ela, ele combinaria com um comparsa, deixaria o comparsa "tomar"
		// uma esfera, e a procuracao continuaria de pe apontando pro beneficiario errado.
		//
		// So na TOMADA (`d.Tomada`), e nao no claim de esfera livre: reivindicar o que nao e de ninguem
		// nao tem vitima, e derrubar a procuracao ali castigaria um doador que nem estava na historia.
		// =========================================================================================
		if (d.Tomada) QuebrarAProcuracao($"a esfera #{alvo.Numero} foi tomada à força por {quem.NomeVisto}");

		int quantas = QuantasSupersTem(quem.Assinatura);
		AnunciarSupers($"{quem.NomeVisto} reivindica a Super Esfera #{alvo.Numero}! "
					 + $"({quantas}/{SuperEsferas.Total})");

		if (exDono.Length > 0)
			RecadoAoDono(exDono, $"Você PERDEU a Super Esfera #{alvo.Numero} para {quem.NomeVisto}.");

		if (quantas >= SuperEsferas.Total)
			Avisar(quem, "as SETE são suas. Chame o Super Shenlong -- se você souber falar com ele.");

		GD.Print($"[super] {quem.Name} tomou a #{alvo.Numero}"
			   + (exNome.Length > 0 ? $" de {exNome}" : " (livre)"));

		// ============================ A POSSE MUDOU: QUEM ESTA OLHANDO FICA SABENDO ============================
		// O pacote saia so pra quem tomou. O ex-dono continuava com o placar antigo na aba World (7/7 tendo
		// seis), e quem estava ao lado da esfera -- que agora e DESENHADA, com o nome do dono embaixo --
		// continuava lendo o dono de antes ate cruzar uma chunk. E um evento raro (dez segundos de canal, ou
		// cinco minutos) e sao sete linhas de pacote: vai pra todo mundo, como no `ConsumirAsSupers`.
		// ========================================================================================================
		if (PosseDaSuperSoPraQuemTomouDeTeste) MandarSupers(quem);
		else foreach (ServerPlayer p in Jogadores) MandarSupers(p);
	}

	// =====================================================================
	// REIVINDICAR -- `Click()` (:1505-1522)
	// =====================================================================
	private void ReivindicarSuper(ServerPlayer pl)
	{
		if (!Espaco.EhEspaco(pl.Zone))
		{ Avisar(pl, "as Super Esferas ficam no espaço -- não em terra firme."); return; }

		if (pl.Ficha.dead || pl.Ficha.KO) { Avisar(pl, "você não está em condições de reivindicar nada."); return; }

		if (_disputasDeSuper.ContainsKey(pl.Id))
		{ Avisar(pl, "você já está num canal de disputa."); return; }

		SuperEsfera? perto = null;
		double melhor = double.MaxValue;
		foreach (SuperEsfera s in _supers)
		{
			double d = (pl.Pos - OndeEstaASuper(s.Numero)).Length;
			if (d > SuperEsferas.AlcanceDeReivindicar || d >= melhor) continue;
			perto = s;
			melhor = d;
		}

		if (perto == null)
		{ Avisar(pl, "não há Super Esfera ao seu alcance. Chegue perto dela."); return; }

		if (string.Equals(perto.Dono, pl.Assinatura, StringComparison.Ordinal))
		{
			Avisar(pl, $"a Super Esfera #{perto.Numero} já é sua "
					 + $"({QuantasSupersTem(pl.Assinatura)}/{SuperEsferas.Total}).");
			return;
		}

		if (_disputasDeSuper.Values.Any(x => x.Numero == perto.Numero))
		{ Avisar(pl, $"a Super Esfera #{perto.Numero} já está sendo disputada agora."); return; }

		bool tomada = perto.Dono.Length > 0;
		double prazo = tomada ? SuperEsferas.SegundosDeDisputa : SuperEsferas.SegundosDeClaim;

		_disputasDeSuper[pl.Id] = new DisputaDeSuper
		{
			Numero = perto.Numero,
			Quem = pl.Id,
			Faltam = prazo,
			Tomada = tomada,
			DonoNoInicio = perto.Dono,
			ProximoAviso = prazo - SuperEsferas.SegundosEntreAvisos,
		};

		Avisar(pl, tomada
			? $"você começa a arrancar a Super Esfera #{perto.Numero} de {perto.DonoNome}. "
			  + $"{prazo:0} s -- e {perto.DonoNome} foi avisado."
			: $"você põe as mãos na Super Esfera #{perto.Numero}. {prazo:0} s parado, a até "
			  + $"{SuperEsferas.AlcanceDaDisputa / ZoneCollision.TileSize:0.###} tiles dela.");

		if (!tomada) return;

		AnunciarSupers($"{pl.NomeVisto} tenta TOMAR a Super Esfera #{perto.Numero} de {perto.DonoNome}!");

		// ============================ O RECADO E O DA CONQUISTA, LITERALMENTE ============================
		// `conq_notify_owner()` (:1547) -- a mesma funcao. Ele entrega na hora se o dono estiver
		// online, e ENFILEIRA pro proximo login dele se nao. E carrega a POSICAO, porque um aviso de
		// "venha defender" sem o lugar e um aviso que nao da pra atender.
		// ==========================================================================================
		Vec2 onde = OndeEstaASuper(perto.Numero);
		(int sx, int sy) = SuperEsferas.CelulaDa(SeedDoUniverso, perto.Numero, _cicloDasSupers);
		RecadoAoDono(perto.Dono,
			$"ALGUÉM está tomando sua Super Esfera #{perto.Numero}! Célula [{sx}:{sy}], "
			+ $"posição ({onde.X:0}, {onde.Y:0}). Você tem {prazo / 60:0} minuto(s).");
	}

	// =====================================================================
	// O PLUGUE DA FASE 2
	// =====================================================================
	// ============================ O PLUGUE DA FASE 2, JA LIGADO ============================
	// `ChamarOSuperShenron`, a LINGUA DOS DEUSES e o PROCURADOR moram em `GameServer.SuperShenron.cs`.
	// O contrato que a Fase 1 escreveu aqui foi cumprido sem reabrir este arquivo, e as quatro clausulas
	// dele valem por escrito: as sete antes da lingua, os DOIS eixos da lingua ligados, a transferencia
	// com beneficiario, e o consumo por `ConsumirAsSupers`.
	// ==================================================================================

	/// <summary>
	/// **AS SETE FORAM CONSUMIDAS.** Funil unico -- a Fase 2 chama isto e mais nada.
	///
	/// `pspace_sdb_scatter()` no fim do `Invocar_Super_Shenron` (:1642): os claims caem, a procuracao
	/// cai junto, e as sete reaparecem em lugares novos. Aqui "lugares novos" e `_cicloDasSupers + 1`,
	/// e a posicao continua sendo funcao pura da semente.
	/// </summary>
	private void ConsumirAsSupers(bool depoisDeUmDesejo = false)
	{
		_cicloDasSupers++;
		SoltarAsSupers();
		// (2026-12-10, o pedido 360) depois de um DESEJO o Super Shenlong dorme 48 h reais (o sdb_reset do admin nao poe pra dormir)
		if (depoisDeUmDesejo) _supersDormemAte = PrazoEmSegundos(SuperEsferas.SegundosDeDescanso);
		SalvarSupers();

		AnunciarSupers("As sete Super Esferas se separam e voam para os confins da galáxia.");
		foreach (ServerPlayer p in Jogadores) MandarSupers(p);
	}

	/// <summary>
	/// **SOLTA TUDO O QUE AS SETE PRENDEM** -- a posse, os canais de disputa, a procuracao, o pedido
	/// registrado, as ofertas de guarda em aberto e a confirmacao de preco.
	///
	/// ============================ UM LUGAR SO, E ISSO FOI MEDIDO ============================
	/// Duas coisas diferentes precisam derrubar EXATAMENTE esta lista: o desejo do Super Shenron
	/// (<see cref="ConsumirAsSupers"/>, o `pspace_sdb_scatter()` do DM) e o `Zerar` da LIMPEZA TOTAL
	/// (<see cref="ZerarSuperEsferas"/>). Escritas em dois lugares, sao duas listas que so continuam
	/// iguais enquanto alguem lembrar de mexer nas duas -- e este projeto ja pagou caro por regra ligada
	/// num chamador e esquecida no outro (o funil das tres quedas de esfera diz isso por escrito).
	///
	/// O QUE MUDA ENTRE OS DOIS NAO E O QUE CAI; e o que acontece DEPOIS: o desejo ANDA o ciclo (as sete
	/// reaparecem noutro lugar) e anuncia no mundo, a limpeza volta o ciclo a ZERO e cala.
	/// ====================================================================================
	///
	/// A PROCURACAO CAI EM AMBOS pelo motivo do DM (`:1642`): as esferas que ela descrevia deixaram de
	/// ser de alguem. Deixa-la de pe faria o proximo dono das sete invocar em nome de um estranho.
	/// </summary>
	private void SoltarAsSupers()
	{
		foreach (SuperEsfera s in _supers) { s.Dono = ""; s.DonoNome = ""; }
		_disputasDeSuper.Clear();

		_benefSig = "";
		_benefNome = "";
		_pedidoDoBenef = "";
		_alvoDoPedido = "";
		_precoPendente = default;
		_ofertasDeGuarda.Clear();
		_ofertasDeDoacao.Clear();   // (2026-12-08, o pedido 324)
	}

	// =====================================================================
	// A LIMPEZA TOTAL
	// =====================================================================
	/// <summary>
	/// **AS SETE VOLTAM LIVRES** -- o `Zerar` deste sistema. Ver o cabecalho de `GameServer.Limpeza.cs`.
	///
	/// ============================ ELAS NAO SOMEM: ELAS RENASCEM SEM DONO ============================
	/// `_supers.Clear()` seco deixaria o universo com ZERO Super Esferas ate o proximo reinicio --
	/// `CarregarSupers` e o unico lugar que popula a lista, e a limpeza roda com o servidor no ar. O
	/// sintoma seria mudo e completo: o radar dourado nao acha nada, `ReivindicarSuper` nunca acha esfera
	/// perto, e o Super Shenron fica inalcancavel pra sempre. Um servidor de primeiro boot **tem** as
	/// sete; um servidor limpo sem elas nao e um primeiro boot, e um servidor mutilado.
	///
	/// E o precedente e o das sagas (`ZerarSagas`), que e a mesma forma: limpar o ESTADO e remontar o
	/// esqueleto de conteudo. Aqui o esqueleto sao as sete linhas 1..7 -- que o `CarregarSupers` ja
	/// garante no boot pelo mesmo argumento (`for(n=1 to 7)`, `ProceduralSpace.dm:1426`).
	/// ==========================================================================================
	///
	/// **O CICLO VOLTA A ZERO, e ele nao e detalhe**: ele e METADE do endereco das sete
	/// (<see cref="SuperEsferas.PosicaoDa"/> = seed do universo + ciclo). A outra metade -- a semente --
	/// ja e re-sorteada por outro inscrito, entao as posicoes mudariam de qualquer jeito; o que o zero
	/// conserta e o retrato: um universo recem-nascido tem `Ciclo: 0` no arquivo, e um herdado nao teria.
	/// </summary>
	private void ZerarSuperEsferas()
	{
		_supers.Clear();
		for (int n = 1; n <= SuperEsferas.Total; n++) _supers.Add(new SuperEsfera { Numero = n });

		_cicloDasSupers = 0;
		_supersDormemAte = 0;   // (2026-12-10, o pedido 360) a limpeza acorda o Super Shenlong
		SoltarAsSupers();
	}

	/// <summary>
	/// QUANTO AS SUPER ESFERAS AINDA PRENDEM -- a contagem que a previa mostra e que a `--wipeteste`
	/// exige em zero depois da limpeza.
	///
	/// ============================ NAO E `_supers.Count`, E O MOTIVO E O MESMO DAS SAGAS ============================
	/// As sete existem SEMPRE. Contar a lista daria 7 num universo recem-nascido, e a bancada -- que
	/// cobra `== 0` depois do wipe -- ficaria vermelha em cima de um servidor perfeito. O que a limpeza
	/// apaga nao e a existencia delas: e o que esta PRESO a elas.
	/// ==========================================================================================================
	///
	/// AS OFERTAS E O PRECO PENDENTE ENTRAM NA SOMA mesmo tendo prazo de um minuto, e por uma razao
	/// estrutural: eles **nao vao pro disco**. Fora desta contagem nao haveria segunda testemunha nenhuma
	/// -- o retrato de conjunto so enxerga o que o arquivo mostra, entao um `Zerar` que os esquecesse
	/// ficaria verde nas duas metades.
	/// </summary>
	private int QuantoAsSupersPrendem() =>
		  _supers.Count(s => s.Dono.Length > 0)
		+ _disputasDeSuper.Count
		+ _ofertasDeGuarda.Count
		+ _ofertasDeDoacao.Count   // (2026-12-08, o pedido 324)
		+ (HaProcuracao ? 1 : 0)
		+ (string.IsNullOrEmpty(_precoPendente.Conta) ? 0 : 1)
		+ (_cicloDasSupers > 0 ? 1 : 0)
		+ (_supersDormemAte > 0 ? 1 : 0);   // (2026-12-10, o pedido 360) o descanso tambem e o que a limpeza apaga

	// =====================================================================
	// REDE -- o radar dourado
	// =====================================================================
	/// <summary>
	/// AS SUPER ESFERAS QUE ESTE JOGADOR PODE VER, mais o sinal do radar e o placar dele.
	///
	/// ============================ POR QUE O SERVIDOR MANDA, SE A POSICAO E PURA ============================
	/// O cliente PODERIA calcular as sete sozinho -- a funcao esta no Core e ele tem a semente. Mandar
	/// mesmo assim e uma decisao, e ela e sobre SIGILO e nao sobre custo: o ciclo e o unico dado que
	/// falta pra montar o mapa do tesouro inteiro, e ele nao viaja. Sem ele, um cliente mexido nao tem
	/// como enumerar as sete.
	///
	/// E o recorte e o mesmo que o resto do espaco ja usa (a CHUNK, ver `Espaco.PertoDeMim`): a esfera
	/// so aparece quando se chega perto. E o `SaveItem = 0` do DM dito de outro jeito -- *"o obj so
	/// existe enquanto o setor esta carregado"*.
	/// ==================================================================================================
	/// </summary>
	private void MandarSupers(ServerPlayer pl)
	{
		if (pl.Peer == null) return;
		pl.Peer.Send(MontarPacoteDeSupers(pl), Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		EscutaDoSinalDourado?.Add((pl.Id, _sinalMandado.GetValueOrDefault(pl.Id, "")));
	}

	/// <summary>Cada pacote das Super que SAIU no fio: (pra quem, a frase do radar que ele levou). Ligada so pela bancada.</summary>
	internal static List<(int Quem, string Sinal)>? EscutaDoSinalDourado;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--diagdesejos` e `--menudodragaoteste`): a troca de dono de uma Super Esfera so
	/// e contada a quem a tomou (ou a quem emprestou e a quem recebeu a guarda) -- quem perdeu fica com o placar
	/// velho, e quem olha pra esfera continua lendo o dono de antes. O que este servidor fez ate 2026-10-11.
	/// Falso em jogo, sempre.
	/// </summary>
	internal bool PosseDaSuperSoPraQuemTomouDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagdesejos`): a lista das Super Esferas nao acompanha a troca de zona -- so
	/// sai quando o corpo cruza uma chunk no espaco. Quem decola ao lado de uma nao a ve (a chunk de chegada ja
	/// nasce carimbada), e quem pousa leva a lista do espaco pro planeta. O que este servidor fez ate 2026-10-11.
	/// Falso em jogo, sempre.
	/// </summary>
	internal bool SupersNaoAcompanhamAZonaDeTeste;

	/// <summary>
	/// O PACOTE DAS SUPER, separado do envio pra a bancada desmonta-lo com o leitor do cliente (mesmo
	/// desenho do `MontarPacoteDeSkills`): o que se quer provar do radar e o que VIAJA, e nao o que uma
	/// funcao ao lado calcularia. Ele anota a frase que saiu -- e ela que o tique de segundo compara.
	/// </summary>
	private NetDataWriter MontarPacoteDeSupers(ServerPlayer pl)
	{
		var perto = new List<(SuperEsfera S, Vec2 P)>();
		foreach (SuperEsfera s in _supers)
		{
			Vec2 p = OndeEstaASuper(s.Numero);
			if (Espaco.EhEspaco(pl.Zone) && Espaco.PertoDeMim(pl.Pos, p)) perto.Add((s, p));
		}

		string sinal = SinalDouradoDe(pl);
		_sinalMandado[pl.Id] = sinal;

		var w = Protocol.Begin(Protocol.S2C.SuperEsferas);
		w.Put((byte)perto.Count);
		foreach ((SuperEsfera s, Vec2 p) in perto)
		{
			w.Put((byte)s.Numero);
			w.Put(p.X);
			w.Put(p.Y);
			w.Put(s.DonoNome);
			w.Put(string.Equals(s.Dono, pl.Assinatura, StringComparison.Ordinal));
		}
		w.Put((byte)QuantasSupersTem(pl.Assinatura));
		w.Put(sinal);

		// (2026-10-29, o pedido 173) O SUPER RADAR: com ele na mochila, as SETE no mapa do espaco -- longe ou perto, de onde o corpo estiver.
		// Vem no FIM do pacote, e o cliente so le se veio (servidor velho). A esfera nao sai do lugar dela (a posse e um registro), entao a
		// marca nao entrega onde mora ninguem. Ver `TemSuperRadar`.
		List<SuperEsfera> noMapa = TemSuperRadar(pl) ? _supers : [];
		w.Put((byte)noMapa.Count);
		foreach (SuperEsfera s in noMapa)
		{
			Vec2 p = OndeEstaASuper(s.Numero);
			w.Put((byte)s.Numero);
			w.Put(p.X);
			w.Put(p.Y);
			w.Put(s.Dono.Length > 0);
		}
		return w;
	}

	/// <summary>(2026-10-29, o pedido 173) O Super Radar esta na mochila? E o portao das sete no mapa (`MontarPacoteDeSupers`).</summary>
	private static bool TemSuperRadar(ServerPlayer pl) => pl.Mochila.Quantos(Jandirus.Core.Items.CatalogoDeItens.SuperRadar) > 0;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--verbsteste`): o sinal dourado sai pra quem NAO tem o Dragon Radar -- o que
	/// este port fez ate 2026-10-10 (o dono, com um Saiyajin sem radar: *"aparece em world falando q te um sinal
	/// dourado 2 celulas dali mas nem tenho radar"*). Falso em jogo, sempre.
	/// </summary>
	internal bool SinalSemRadarDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--verbsteste`): o radar mede da posicao CRUA do corpo mesmo em terra firme --
	/// ou seja, compara o pixel do MAPA do planeta com o pixel do ESPACO. Todo planeta vira a celula (0,0) do
	/// universo, e quem pisa em Vegeta "sente" o que so se sente da Terra. Falso em jogo, sempre.
	/// </summary>
	internal bool RadarMedeDoChaoDeTeste;

	/// <summary>A frase que cada jogador recebeu por ultimo. E o que faz o radar sair SO QUANDO MUDA.</summary>
	private readonly Dictionary<int, string> _sinalMandado = [];

	/// <summary>
	/// **A FRASE DO RADAR DOURADO DESTE JOGADOR** -- vazia sem o aparelho, sem lugar no espaco ou sem sinal.
	///
	/// ============================ OS DOIS PORTOES QUE O PORT TINHA PERDIDO ============================
	/// No DM a frase mora no cabecalho da aba Nav (`pspace_nav_header`, `ProceduralSpace.dm:1388-1407`), e a
	/// aba desiste antes de chama-lo em dois casos (`HtmlUI.dm:339-345`): `if(!hasnav)` -- sem o aparelho nao
	/// ha leitura -- e `if(Planet != "Space")`. Aqui a frase desceu pra aba World junto com as esferas (a Nav
	/// ganhou portao de item e as esferas nao podiam ficar atras dele) e chegou la SEM aparelho nenhum: todo
	/// mundo a lia, com a palavra RADAR na frente.
	///
	/// **O APARELHO E O DRAGON RADAR** (decisao do dono, 2026-10-10; divergencia declarada do `hasnav` do
	/// `HtmlUI.dm:339`): e o item que o jogador chama de radar, e e a MESMA posse que o radar das esferas
	/// comuns cobra (<see cref="UsarORadar"/>). Sem ele a frase nem e calculada -- o que nao viaja nao se le
	/// com um cliente mexido, e a celula de uma Super Esfera e exatamente o mapa do tesouro.
	///
	/// ============================ E DE ONDE SE MEDE ============================
	/// `pl.Pos` so e posicao de ESPACO pra quem esta no espaco. Em terra firme ele e o pixel do mapa do
	/// planeta (0 a 32.000), e comparar isso com a posicao de uma Super Esfera punha TODO planeta na celula
	/// (0,0) do universo: quem pisava em Vegeta -- a treze celulas da Terra -- lia o sinal que so a Terra
	/// alcanca. Em terra firme mede-se de ONDE O PLANETA ESTA (a mesma conta do `SortearMundoParaDestruir`);
	/// onde o corpo nao tem lugar no ceu (Outro Mundo, interior, a propria mente) nao ha leitura, que e o
	/// `Sem sinal` do `HtmlUI.dm:343` no unico caso em que ele continua verdadeiro.
	/// ==========================================================================
	/// </summary>
	private string SinalDouradoDe(ServerPlayer pl)
	{
		if (!SinalSemRadarDeTeste && pl.Mochila.Quantos(Jandirus.Core.Items.CatalogoDeItens.Radar) <= 0) return "";

		Vec2? deOnde = RadarMedeDoChaoDeTeste || Espaco.EhEspaco(pl.Zone) ? pl.Pos : CorpoDaZona(pl.Zone)?.Pos;
		if (deOnde is not { } eu) return "";

		int maisProxima = int.MaxValue;
		Vec2 ondeAMaisProxima = default;
		int sentidas = 0;

		foreach (SuperEsfera s in _supers)
		{
			Vec2 p = OndeEstaASuper(s.Numero);

			// A distancia e em CELULAS -- ver `SuperEsferas.CelulasEntre`.
			int celulas = SuperEsferas.CelulasEntre(eu, p);
			if (celulas > SuperEsferas.CelulasDeSinal) continue;

			sentidas++;
			if (celulas >= maisProxima) continue;
			maisProxima = celulas;
			ondeAMaisProxima = p;
		}

		return sentidas == 0 ? "" : SuperEsferas.SinalDoRadar(maisProxima, ondeAMaisProxima, sentidas);
	}

	/// <summary>
	/// O RADAR SE CONFERE UMA VEZ POR SEGUNDO, e sai so pra quem a frase mudou.
	///
	/// A frase muda por tres caminhos que nao passam pela troca de chunk do <see cref="TickDoEspaco"/>: o
	/// aparelho entra ou sai da mochila (fabricar, largar, ser saqueado -- meia duzia de portas, e a proxima
	/// que nascer nao vai lembrar de avisar), o corpo pousa ou decola (a medida troca de origem) e o ciclo
	/// anda. Um ouvinte em cada porta seria a lista que envelhece; a comparacao custa sete posicoes por dono
	/// de radar, e pra quem nao tem o aparelho ela e uma consulta a mochila.
	/// </summary>
	private void ConferirOsRadares()
	{
		foreach (ServerPlayer p in Jogadores)
			if (!string.Equals(SinalDouradoDe(p), _sinalMandado.GetValueOrDefault(p.Id, ""), StringComparison.Ordinal))
				MandarSupers(p);
	}

	/// <summary>Uma linha pra todo mundo. Mesmo canal do `AnunciarNoMundo`; a escuta e da bancada.</summary>
	private void AnunciarSupers(string texto)
	{
		if (texto.Length == 0) return;
		EscutaDasSupers?.Add(texto);
		AnunciarNoMundo(texto);
	}

	// =====================================================================
	// OS VERBOS
	// =====================================================================
	private bool ComandoDeSuperEsferas(ServerPlayer pl, string cmd, string arg)
	{
		switch (cmd)
		{
			case "sdb_status": StatusDasSupers(pl); return true;
			case "sdb_reivindicar": ReivindicarSuper(pl); MandarSupers(pl); return true;
			case "sdb_invocar": ChamarOSuperShenron(pl, arg); return true;

			// ADMIN: `Galaxy_SuperDB_Reset()` (:1719-1728). Re-espalha e apaga os claims -- e o mesmo
			// funil do desejo, porque e a mesma coisa que acontece.
			case "sdb_reset":
				if (!EhAdmin(pl)) return false;
				ConsumirAsSupers();
				Avisar(pl, $"as sete Super Esferas foram re-espalhadas (ciclo {_cicloDasSupers}).");
				return true;

			// A LINGUA, O PROCURADOR E O DESEJO moram em `GameServer.SuperShenron.cs`. Uma entrada so no
			// roteador: dois `switch` do mesmo prefixo em arquivos diferentes seriam duas listas que
			// divergem no dia em que alguem renomeasse um verbo.
			default: return ComandoDoSuperShenron(pl, cmd, arg);
		}
	}

	/// <summary>
	/// `Super_Esferas_Status()` (:1683-1700) -- o placar SEM entregar onde elas estao.
	///
	/// Essa e a regra do verb no original e ela e boa: ele diz quem tem quantas e quantas estao
	/// livres, e nada de posicao. Quem quer o lugar usa o radar, e o radar exige chegar perto.
	/// </summary>
	private void StatusDasSupers(ServerPlayer pl)
	{
		Avisar(pl, "-- Super Esferas do Dragão --");
		Avisar(pl, $"  livres: {_supers.Count(s => s.Dono.Length == 0)}/{SuperEsferas.Total}");
		if (SupersDescansam())   // (2026-12-10, o pedido 360)
			Avisar(pl, string.Format(SuperEsferas.FraseDoDescansoNoPlacar, HorasDoDescanso()));

		foreach (var g in _supers.Where(s => s.Dono.Length > 0)
								 .GroupBy(s => s.DonoNome)
								 .OrderByDescending(g => g.Count()))
			Avisar(pl, $"  {g.Key}: {g.Count()}");

		Avisar(pl, $"  você: {QuantasSupersTem(pl.Assinatura)}/{SuperEsferas.Total}");

		// AS DUAS LINHAS FINAIS DO VERB DO DM (`:1699-1700`), e as duas sao informacao que nao existe em
		// nenhum outro lugar da tela: se voce fala a lingua, e se ha uma procuracao de pe.
		ConferirALingua(pl);
		Avisar(pl, pl.Ficha.godtongue
			? "  você FALA a língua dos deuses."
			: "  você NÃO fala a língua dos deuses (cargos divinos falam, e o sangue Kai ou Demigod "
			+ "nasce com ela; quem a aprende por inteiro, ouvindo, também fala) -- ou empreste as sete a quem fale, com sdb_transferir.");

		if (HaProcuracao)
			Avisar(pl, $"  guarda emprestada: o desejo será de {_benefNome}"
					 + (_pedidoDoBenef.Length > 0
						? $", e o pedido dele(a) já está registrado ({_pedidoDoBenef})."
						: ", e ele(a) ainda não registrou o pedido."));

		Avisar(pl, "  elas ficam no ESPAÇO, do tamanho de um planetoide. Não se carregam -- "
				 + "reivindique-as chegando perto.");
	}
}
