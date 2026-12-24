using System;
using System.Linq;
using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// QUEBRAR O CENARIO COM AS MAOS -- e nao so voando nele.
///
/// ============================ O QUE FALTAVA ============================
/// A destruicao tinha dois caminhos e os dois eram indiretos: a parede caia quando um corpo
/// ARREMESSADO batia nela, e o chao rachava sob um golpe PESADO que acertou alguem. Socar uma
/// parede de proposito nao fazia nada -- o golpe sem alvo saia por `AnunciarSocoNoAr` e voltava.
///
/// No original socar cenario e um caminho de primeira classe (`attack_proc.dm:95-112`): quando nao
/// ha ninguem na frente, o soco olha o que ESTA la, e o que estiver aguenta ou nao.
/// =======================================================================
///
/// ============================ TURF E OBJ SE QUEBRAM DIFERENTE ============================
/// Ver <see cref="Armadura"/> pro porque. Em resumo:
///
///   PAREDE/CHAO: limiar. `expressedBP >= Resistencia` e, no soco, um `prob(34)` -- a parede nao
///   cede sempre, e por isso socar um muro e uma sequencia e nao um clique.
///
///   OBRA (arvore, bancada, banco, maquina): armadura acumulada, sem sorteio. Cada pancada tira
///   `dano - 0,75 x armaduraMaxima`, e ela some quando zera.
///
/// A OBRA VEM PRIMEIRO na consulta porque ela OCUPA a celula: uma bancada assentada bloqueia por
/// cima do chao, e perguntar do turf antes derrubaria o piso debaixo dela deixando a bancada
/// flutuando sobre um buraco.
/// =========================================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// `prob(34)` do `attack_proc.dm:104` -- a chance de UM soco derrubar o tile que ele alcanca.
	///
	/// O sorteio nao existe no arremesso (la a parede cede na hora) e existe aqui de proposito: um
	/// soco que sempre derruba transforma qualquer parede em porta, e o original quis que abrir
	/// caminho na mao custasse tempo.
	/// </summary>
	private const double ChanceDoSocoDerrubar = 0.34;

	/// <summary>
	/// SOCOU E NAO HAVIA NINGUEM: tem cenario na frente? Devolve se o golpe encontrou ALGUMA coisa.
	///
	/// Devolver `true` sem quebrar nada e o caso comum e esta certo -- o punho bateu na parede, ela
	/// aguentou. Quem chama usa isso pra narrar "voce soca a parede" em vez de "voce soca o ar".
	/// </summary>
	private bool SocarCenario(ServerPlayer a, int nivel = 1)
	{
		Vec2 frente = MeleeArea.Frente(a.Facing);
		var alvo = new Vec2(a.Pos.X + frente.X * ZoneCollision.TileSize,
							a.Pos.Y + frente.Y * ZoneCollision.TileSize);
		(int cx, int cy) = CelulaDoPonto(alvo);

		double bp = a.Ficha.expressedBP;

		// ---- 1. UMA OBRA NA CELULA? ----
		if (ObraNaCelula(a.Zone, cx, cy) is { } obra)
		{
			Baque(a, nivel);
			Estragar(obra, bp, a);
			return true;
		}

		// ---- 1b. UMA NAVE NA CELULA? ----
		// O `verb/Destroy` do `obj/PlayerShip` (`ShipVessel.dm:239-247`) e um verb de clique: `set src
		// in view(6)`, e ele bate com `usr.expressedBP / 7 * usr.Ephysoff`. Aqui ele entra pelo SOCO,
		// que e o caminho de primeira classe deste port pra quebrar cenario -- e com o mesmo `bp` que
		// a obra recebe, pra a nave e a bancada do mesmo dono cairem sob a mesma forca.
		//
		// DEPOIS DA OBRA E ANTES DO TURF, no mesmo lugar em que a obra entra e pelo mesmo motivo: a
		// nave OCUPA a celula (ela e parede pelo `AplicarColisaoDasObras`), e perguntar do chao antes
		// derrubaria o piso debaixo dela.
		if (NaveNaCelula(a.Zone, cx, cy) is { } nave)
		{
			Baque(a, nivel);
			EstragarNave(nave, bp, a);
			return true;
		}

		// ---- 1c. UM BLOCO ERGUIDO NA CELULA? ----
		// A parede e a porta fechada que um jogador ergueu (`GameServer.Blocos.cs`). Antes do turf pelo
		// mesmo motivo da obra e da nave: o bloco OCUPA a celula, e perguntar do chao antes derrubaria o
		// cenario debaixo dele pela resistencia do MAPA (20) em vez da dele.
		if (BlocoQueBarra(a.Zone, cx, cy) is { } bloco)
		{
			Baque(a, nivel);
			SocarBloco(a, bloco, bp);
			return true;
		}

		// ---- 1d. UMA ROCHA DE MINERIO NA CELULA? ----
		// Antes do turf pelo motivo de sempre: a rocha OCUPA a celula, e perguntar do chao antes racharia o
		// piso debaixo dela e diria "o cenario cede" com a rocha de pe. Ela nao se quebra no soco -- o dono
		// pediu a coleta pela tecla E (`GameServer.Rochas.cs`); no DM e o contrario, o no de minerio se
		// colhe socando (`attack_proc.dm:26-45`). O punho bate, faz barulho, e o aviso diz o caminho.
		if (RochaNaCelula(a.Zone, cx, cy))
		{
			Baque(a, nivel);
			Avisar(a, "a rocha de minério aguenta o soco -- chegue perto e aperte E pra quebrar e coletar.");
			return true;
		}

		// ---- 1e. UMA ARVORE? ----
		// Ela e tile, e cairia pela regra do turf logo abaixo -- o limiar de 20 com 34% por golpe, que deixava o
		// novato socando pra sempre. O tronco tem regra propria, paga recurso a quem derruba e rebrota: ver
		// `GameServer.Lenha.cs`. Antes do turf pelo motivo dos quatro de cima: quem esta na celula responde por ela.
		if (SocarArvore(a, cx, cy, nivel)) return true;

		// ---- 2. UM TILE DENSO? ----
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(a.Zone);

		// ============================ AGUA NAO SE SOCA ============================
		// A pergunta inteira ("o punho alcanca o cenario desta celula?") e do `ClasseDeAgua`, e nao
		// de duas linhas escritas aqui -- ver `ClasseDeAgua.SocoAlcanca`, que testa a agua ANTES do
		// bitset. Hoje isso nao muda desfecho nenhum (agua nao esta no `.col`, entao o `BlockedCell`
		// ja diria nao), e e de proposito: no dia em que alguem marcar agua no `.col` (a tentacao
		// obvia, "e tipo uma parede"), o lago viraria cenario socavel e o `DerrubarCelula` o abriria
		// em chao seco permanente, sem nada dizendo que aquilo esta errado.
		//
		// E o que o dono pediu, na letra: "ela e tipo uma parede, mas N DA PRA SOCAR (igual o
		// chao)". No original o punho tambem nao a alcanca -- `attack_proc.dm:96` exige
		// `T.Resistance && T.density`, e agua tem `density = 0`.
		//
		// ESTA E A FUNCAO QUE A BANCADA MEDE (`agua-prova`, familia 3), e por isso ela mora no Core:
		// enquanto a regra estava escrita aqui dentro, a bancada so conseguia testar uma copia dela.
		// ==========================================================================
		if (mapa == null || !ClasseDeAgua.SocoAlcanca(mapa, cx, cy)) return false;

		// O SOM SAI ANTES DE SABER SE QUEBROU, e sai sempre. E o que o original faz
		// (`attack_proc.dm:99-103`: os sons de soco vem antes do `prob(34)`), e e o que da peso a
		// bater numa parede que aguenta -- silencio ali seria indistinguivel de socar o vazio.
		Baque(a, nivel);

		if (mapa.NaBorda(cx, cy)) { Avisar(a, "isto e o limite do mundo -- nao ha o que quebrar."); return true; }

		// ============================ O `destroyable = 0`, AGORA DE VERDADE ============================
		// A linha da borda logo acima ERA a aproximacao dele, e o comentario que estava aqui dizia
		// isso com todas as letras. A aproximacao vale pra beirada e nao vale pro miolo: as costuras
		// de `/turf/Other/Blank` do Templo estao a centenas de tiles de qualquer margem, e eram elas
		// que o dono socava e via cair. Ver `ZoneCollision.Indestrutivel` e `DerrubarCelula`, que e
		// quem recusa de fato -- esta linha existe pra AVISAR, e nao pra decidir.
		//
		// O `Baque` ja saiu acima, e continua saindo: no original os sons de soco vem antes do
		// `T.Destroy()` (`attack_proc.dm:99-105`), entao bater no que nao cede sempre fez barulho.
		// ==============================================================================================
		if (mapa.Indestrutivel(cx, cy))
		{
			Avisar(a, "seu punho nao arranha isto -- e mais duro que o mundo.");
			return true;
		}

		if (bp >= Empurrao.ResistenciaPadrao && _rng.NextDouble() < ChanceDoSocoDerrubar)
		{
			DerrubarCelula(a.Zone, cx, cy);
			Avisar(a, "o cenario cede sob o seu punho.");
		}
		return true;
	}

	/// <summary>
	/// O BAQUE DE TER ACERTADO ALGUMA COISA -- o MESMO som e a mesma faisca de acertar um corpo.
	///
	/// ============================ POR QUE REUSAR O EVENTO DE GOLPE ============================
	/// A alternativa seria um pacote proprio de "soco em cenario", e ele teria que reaprender tudo
	/// que o relato de golpe ja sabe fazer: o assobio de quem bate, o baque no nivel certo, a
	/// faisca, o tremor de tela de quem levou o impacto na cara. Seriam duas descricoes do mesmo
	/// impacto, e a segunda ficaria pra tras na primeira vez que alguem mexesse na primeira.
	///
	/// `Alvo = 0` E O QUE FAZ ISSO FUNCIONAR SEM MUDAR O CLIENTE. Ele ja trata o alvo ausente:
	/// `Som(quemLeva ?? quemBate, ...)` toca o baque em quem bateu, e o meio do impacto vira a
	/// posicao dele. Pra um soco em parede isso e exatamente o certo -- o punho e a parede estao
	/// no mesmo lugar.
	/// ==========================================================================================
	/// </summary>
	private void Baque(ServerPlayer a, int nivel)
	{
		var e = new Protocol.HitEvent
		{
			Atacante = a.Id,
			Alvo = 0,
			Desfecho = (byte)Desfecho.Acertou,
			Nivel = (byte)Math.Clamp(nivel, 1, 3), Golpe = GolpeDesenhadoDe(a),
			PosAtacante = a.Pos,
			Membro = "",
		};

		var w = Protocol.Begin(Protocol.S2C.Hit);
		e.Write(w);

		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
			o.Peer?.Send(w, Protocol.ChannelState, DeliveryMethod.Unreliable);
	}

	/// <summary>
	/// UMA PANCADA NUMA OBRA. Vale pro soco e pro corpo arremessado -- a regra e a mesma, so o
	/// numero muda (o soco usa o BP de quem bate, o voo usa a forca do arremesso).
	///
	/// <paramref name="autor"/> so serve pra avisar quem bateu; pode ser nulo (o corpo que voa
	/// pode nao ser o culpado).
	/// </summary>
	private void Estragar(Obra o, double dano, ServerPlayer? autor)
	{
		Construcao? c = _obras?.Get(o.Tipo);
		string nome = c?.Nome ?? o.Tipo;

		// ============================ O QUE NAO SE QUEBRA ============================
		// `turf/Teleporters` tem `destroyable = 0` no DM (`Code/Turfs.dm:102`), e a porta da Sala do
		// Tempo e um deles. Ela virou mobilia pra ganhar a tecla E (ver `GameServer.SalaDoTempo.cs`),
		// e mobilia de mapa nasce com a armadura PADRAO -- ou seja, cai no primeiro soco de
		// qualquer um. Isso e inofensivo num banco (ele volta no proximo boot), e nao e aqui: a
		// porta e o UNICO caminho pra dentro do z13, e um soco a esmo trancaria a sala pro servidor
		// inteiro ate alguem reiniciar.
		//
		// A GUARDA E POR TIPO e nao um campo do catalogo porque `destroyable` nao e extraido hoje
		// -- o dia em que outra coisa indestrutivel entrar no catalogo, o certo e o extrator trazer
		// o campo e esta linha virar `c?.Destrutivel == false`.
		if (o.Tipo == TipoDaPorta)
		{
			if (autor != null) Avisar(autor, $"{nome} não cede: a barreira mágica engole a pancada.");
			return;
		}

		double antes = o.Armadura;
		o.Armadura = Armadura.Bater(o.Armadura, o.ArmaduraMax, dano);

		if (o.Armadura >= antes)
		{
			// NAO ARRANHOU. E o `superarmor`: dano abaixo de 75% da armadura maxima nao entra. Sem
			// este aviso o jogador socaria um poste por um minuto achando que o jogo esta quebrado.
			if (autor != null) Avisar(autor, $"{nome} nem balanca -- voce nao bate forte o bastante.");
			return;
		}

		if (!Armadura.Cedeu(o.Armadura))
		{
			if (autor != null)
				Avisar(autor, $"{nome} range ({o.Armadura / o.ArmaduraMax * 100:0}% inteira).");
			MandarObras(o.Zona);
			return;
		}

		// ---- CEDEU ----

		// ============================ E SE ELE TINHA UMA FORNADA DENTRO, ELA MORRE COM ELE ============================
		// `on_destroyed` (`DNALabs.dm:350-353`): destruir o Bio-Android Lab CANCELA a gestacao, e o
		// anuncio vai pro servidor inteiro. Isso e metade da mecanica -- o preco de doze horas de
		// gestacao e ter que DEFENDER o tanque, e um preco que ninguem sabe que esta pagando nao e
		// preco nenhum.
		//
		// ATE AQUI O LAB CAIA CALADO: o dono nao era avisado, o mundo nao ficava sabendo, e a
		// `Fornada` sumia junto com a obra na lista. Um jogador podia perder meio milhao de zeni,
		// quatro amostras e meio dia de espera sem NUNCA descobrir o que aconteceu -- e ainda voltar
		// pro lugar procurando o laboratorio.
		//
		// O AVISO E POR CONTA e nao por id de sessao: o dono pode ter deslogado e voltado no meio da
		// gestacao, e e a conta que a `Gestacao` guarda.
		// ==========================================================================================================
		if (o.Fornada is { } fornada)
		{
			ServerPlayer? dono = _players.Values.FirstOrDefault(p => p.Conta == fornada.DonoConta);
			if (dono != null)
				Avisar(dono, fornada.PrometidaEm > 0
					? $"seu Bio-Android Lab foi DESTRUIDO. A criatura morreu no tanque, e as "
					  + $"{fornada.Amostras.Count} amostra(s) se perderam com ela."
					: $"seu Bio-Android Lab foi DESTRUIDO -- as {fornada.Amostras.Count} amostra(s) "
					  + "que estavam no tanque se perderam.");

			if (fornada.PrometidaEm > 0)
				AnunciarNoMundo($"o experimento do Bio-Android Lab de {o.DonoNome} foi INTERROMPIDO: "
								+ "o tanque se rompeu e o que crescia la dentro morreu.");

			o.Fornada = null;
		}

		// ============================ E SE ELE TINHA ALGUEM DENTRO, ESSE ALGUEM SAI ============================
		// `SealingItem/Del()` (`Sealing.dm:140-144`): quebrar o pote SOLTA o selado. E o irmao exato
		// do bloco de cima -- destruir a construcao tem que desfazer o que ela segurava --, e e a
		// interacao principal do Mafuba no jogo original: quem quer o preso de volta nao precisa
		// bater no preso, precisa achar o pote. Ver `GameServer.Selo.cs`.
		PoteFoiAoChao(o);
		OOvoQuebrou(o);   // (2026-10-17) o ovo leva o filho que ia nascer dele -- `GameServer.Filhos.cs`
		OQueEstavaGuardadoCai(o);   // (v0.2.1) o deposito destruido larga no chao o que guardava -- `GameServer.TechDeBolso.cs`

		_noChao.Remove(o);
		if (!o.DoMapa) GravarMundo();

		ZoneKey zona = o.Zona;

		// A COLISAO E REFEITA PELA LISTA INTEIRA (ver `AplicarColisaoDasObras`): tirar a obra sem
		// isto deixaria a parede dela no lugar, e o corpo levaria correcao num ponto vazio.
		AplicarColisaoDasObras(zona);
		MandarObras(zona);

		// A CELULA DELA CAI JUNTO, e nas duas pontas -- ver `ACelulaDaObraCaiu`.
		(int cx, int cy) = CatalogoDeObras.Celula(o.X, o.Y);
		ACelulaDaObraCaiu(zona, cx, cy);

		GD.Print($"[server] {nome} (#{o.Id}) foi ao chao em {o.Zona}"
				 + (autor != null ? $" -- {autor.Name} com {dano:0} de forca" : ""));
		if (autor != null) Avisar(autor, $"{nome} vem abaixo.");
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada): a obra cai e o servidor so AVISA que a celula caiu -- nao a anota nem a abre.
	/// E o mundo de antes do conserto, no mesmo binario: a macieira derrubada deixa a celula barrando.
	/// Falso em jogo, sempre.
	/// </summary>
	public static bool ObraCaidaSoAvisaDeTeste;

	/// <summary>
	/// ============================ A OBRA CAIU: A CELULA DELA CAI COM ELA, NAS DUAS PONTAS ============================
	/// A queixa do dono (2026-10-09): a macieira destruida deixava *"um bloco de terra q tem colisao ai vc tem q
	/// quebrar esse bloco de terra tb"*, e ele pediu que ela quebrasse *"como todos os outros objetos do jogo (o chao
	/// em baixo fica terra e nao cria um objeto com o icone da terra q tem fisica)"*.
	///
	/// O "bloco de terra" era a propria celula. A mobilia que o MAPA traz (medido nos `.objetos`: 23 macieiras, 18
	/// bancos, 10 bancadas de pesquisa) barra por DOIS caminhos: a camada das obras (`AplicarColisaoDasObras`), que
	/// sai com ela, e o bit do `.col`, que o conversor assa de proposito (`MapConverter`: "A COLISAO CONTINUA NO
	/// `.col`, como a da porta"). Daqui so saia o AVISO (`MandarCelulaCaida`): o cliente soltava a poeira, pintava
	/// terra batida e abria a celula na copia DELE, e o servidor seguia com a parede do arquivo. O corpo levava
	/// correcao em cima de um chao de terra, e so passava depois que outro soco derrubasse a "parede" pelo caminho
	/// do turf (`SocarCenario`, passo 2) -- o segundo bloco que o dono tinha de quebrar. Quem chegava depois nem a
	/// terra via: a celula nao entrava no retrato (`MandarCenario`), e sobrava uma parede sem desenho.
	///
	/// A macieira e so a que se ve: fica ao ar livre e todo mundo passa por ela. Banco e bancada tinham o mesmo
	/// defeito, e a obra erguida por jogador tinha a metade dele (a terra batida que so quem viu a queda enxergava).
	///
	/// AGORA A CELULA ENTRA NO ESTRAGO DA ZONA, como entra a parede que cai: anotada no `_cenarioCaido` (o retrato
	/// de quem chega, o `Restaurar` do admin) e aberta no mapa do servidor. E um caminho PROPRIO, e nao o
	/// `DerrubarCelula`, porque as recusas de la guardam CENARIO (o `destroyable = 0`, a barreira do Outro Mundo) e
	/// isto nao e cenario: e a pegada da propria obra, que acabou de sair.
	///
	/// DIVERGENCIA DECLARADA (ja era do port, e o dono a descreve como o certo): no DM o `obj` destruido some e o
	/// turf debaixo fica o que era -- `obj/proc/testDestroy` chama `deleteMe(src)` e so (`barrier.dm:41-49`), e a
	/// arvore nem poeira levanta (`obj/Trees`: `fragile=1`, `createDust=0`, `Plants.dm:15-20`). Aqui o chao debaixo
	/// vira terra batida, o mesmo `Ground8` da parede que cai.
	/// ====================================================================================================================
	/// </summary>
	private void ACelulaDaObraCaiu(ZoneKey zona, int cx, int cy)
	{
		if (!ObraCaidaSoAvisaDeTeste)
		{
			if (!_cenarioCaido.TryGetValue(ChaveDeEstado(zona), out HashSet<(int X, int Y)>? caidas))
				_cenarioCaido[ChaveDeEstado(zona)] = caidas = [];
			caidas.Add((cx, cy));
			AbrirACelulaCaida(zona, cx, cy);
		}

		// A POEIRA SAI NO LUGAR DELA: o pacote de cenario e o canal de "caiu alguma coisa aqui" que o cliente ja
		// sabe desenhar (poeira, faisca, terra batida) -- ver `World.AplicarEstrago`.
		MandarCelulaCaida(zona, cx, cy);
	}

	// =====================================================================
	// O KI CONTRA O CENARIO (dono, 2026-10-13)
	// =====================================================================
	/// <summary>
	/// **UM TIRO DE KI BATEU NESTA CELULA** -- *"esferas de ki, kiai etc deveriam quebrar paredes assim como soco"*.
	///
	/// A REGRA E A DO SOCO, degrau por degrau (<see cref="SocarCenario"/>): quem OCUPA a celula responde por ela, na
	/// mesma ordem -- a obra pela armadura acumulada, a nave idem, o bloco erguido pela resistencia dele com o
	/// sorteio do soco, a rocha de minerio aguenta, e o tile denso cai com `prob(34)` se a forca alcanca a
	/// resistencia do cenario. O QUE MUDA: a forca e o poder do TIRO, e ninguem e avisado linha a linha (o autor
	/// esta a uma tela de distancia; a parede que range nao e assunto do chat dele). A ARVORE entra pela regra do
	/// tile -- vira toco e rebrota, sem pagar madeira a ninguem (o pagamento e so do soco: ver `SocarArvore`).
	///
	/// No DM a bola que encosta em turf denso ou em obj `fragile`/`density` chama `explode()` (`objects.dm:557-566`),
	/// e e a explosao que decide se o turf cai (`Resistance &lt;= strength/dist`, `prob(80)`). Aqui a bola comum fica
	/// com a chance do soco, que e o que o dono pediu; os 80% sao do estouro grande (<see cref="EstragarOCenarioNaExplosao"/>).
	/// Devolve se havia cenario ali.
	/// </summary>
	private bool BaterNoCenarioComKi(ZoneKey zona, int cx, int cy, double forca, ServerPlayer? autor)
	{
		if (KiContraCorpo.KiNaoEstragaCenarioDeTeste) return false;

		if (ObraNaCelula(zona, cx, cy) is { } obra) { Estragar(obra, forca, null); return true; }
		if (NaveNaCelula(zona, cx, cy) is { } nave) { EstragarNave(nave, forca, null); return true; }
		if (BlocoQueBarra(zona, cx, cy) is { } bloco)
		{
			double limiar = BlocoCaiComoCenarioDeTeste ? Empurrao.ResistenciaPadrao : bloco.Resistencia;
			if (forca >= limiar && _rng.NextDouble() < ChanceDoSocoDerrubar) DerrubarBloco(bloco, autor);
			return true;
		}
		if (RochaNaCelula(zona, cx, cy)) return true;

		if (MapaDaZonaOuCatalogo(zona) is not { } mapa || !ClasseDeAgua.SocoAlcanca(mapa, cx, cy)) return false;
		if (mapa.NaBorda(cx, cy) || mapa.Indestrutivel(cx, cy)) return true;
		if (forca >= Empurrao.ResistenciaPadrao && _rng.NextDouble() < ChanceDoSocoDerrubar && DerrubarCelula(zona, cx, cy))
			CelulasQuebradasPorKiDeTeste++;
		return true;
	}

	/// <summary>
	/// **A EXPLOSAO DE KI NO CENARIO** -- *"explosoes de ataque de ki como esferas grandes e beams alem da cratera
	/// devem dar dano em area na regiao da explosao, paredes e construçoes tb levam o dano, podendo destruid varias
	/// paredes em volta da explosao e tiles de chao tb"*.
	///
	/// Toda celula dentro do raio recebe a forca do tiro descontada pela distancia -- a MESMA reta que fere os
	/// corpos (`KiContraCorpo.FracaoDaExplosao`: inteira no centro, um quarto na beirada):
	///   * a OBRA e a NAVE levam a pancada na armadura, UMA vez por explosao (a que ocupa duas celulas nao apanha
	///     em dobro), pelas portas de sempre (<see cref="Estragar"/>, `EstragarNave`);
	///   * o BLOCO ERGUIDO cai se a forca alcanca a resistencia dele (`DerrubarBlocoSeAguenta`, sem sorteio --
	///     como o corpo arremessado);
	///   * a PAREDE do mapa cai com `KiContraCorpo.ChanceDeParedeNaExplosao`, e o CHAO racha com uma chance que
	///     desce do centro pra beirada (`ChanceDeChaoNaExplosao`), os dois pelo limiar de sempre.
	/// Quem recusa continua recusando no lugar de sempre: a beirada do mundo, o que nao se quebra, o Outro Mundo, a
	/// rocha de minerio (`DerrubarCelula`). A agua e a nuvem nao racham.
	///
	/// UMA PASSADA PELAS OBRAS, e nao uma por celula: o `ObraNaCelula` varre a lista inteira do servidor, e um
	/// estouro de oito tiles de raio perguntaria isso 289 vezes.
	/// Devolve quantas celulas cederam.
	/// </summary>
	/// <summary>
	/// DEFEITO INJETADO (bancada `--v021teste`, familia K3): o estouro nao confere se a zona TEM chave -- e numa zona
	/// sem ninguem (o tiro de quem saiu do planeta) o catalogo e perguntado por um nome nulo e o tique estoura.
	/// </summary>
	internal static bool EstouroSemConferirAZonaDeTeste;

	/// <param name="colossal">(v0.3.0) A explosao da Genkidama: o chao do miolo racha quase inteiro
	/// (`KiContraCorpo.ChanceDeChaoNaExplosaoColossal`) -- a cratera ENORME do pedido.</param>
	private int EstragarOCenarioNaExplosao(ZoneKey zona, Vec2 onde, double raioPx, double forca, ServerPlayer? autor,
																	   bool colossal = false)
	{
		if (KiContraCorpo.KiNaoEstragaCenarioDeTeste || raioPx <= 0) return 0;

		// A ZONA SEM NINGUEM NAO TEM CHAVE. A lista de tiros so guarda o HASH da zona, e a chave inteira sai do
		// primeiro corpo que estiver nela (`MapaDaZonaDoHash`) -- sem corpo nenhum ela vem vazia, com o nome nulo. E
		// o caso do tiro de quem saiu do planeta (deslogou, decolou, morreu) antes de a bola acabar: ela chega ao fim
		// do alcance num mundo vazio. Sem esta linha o catalogo era perguntado por um nome nulo e a excecao subia
		// ate o `Tick()` -- o resto daquele quadro (os outros tiros, os embates, o retrato do mundo) nao rodava.
		// Nao ha o que estragar que alguem va ver: sem chave nao se acha nem o mapa, nem as obras, nem os blocos.
		if (zona.Name is null && !EstouroSemConferirAZonaDeTeste) return 0;
		if (MapaDaZonaOuCatalogo(zona) is not { } mapa) return 0;

		const int T = ZoneCollision.TileSize;
		int cx0 = (int)Math.Floor(onde.X / T), cy0 = (int)Math.Floor(onde.Y / T);
		int alcance = (int)Math.Ceiling(raioPx / T);

		// QUEM ESTA DE PE NA REGIAO, numa passada so.
		var obras = new Dictionary<(int, int), Obra>();
		foreach (Obra o in _noChao)
		{
			if (!o.Zona.Equals(zona)) continue;
			(int ox, int oy) = CatalogoDeObras.Celula(o.X, o.Y);
			if (Math.Abs(ox - cx0) <= alcance && Math.Abs(oy - cy0) <= alcance) obras.TryAdd((ox, oy), o);
		}
		var naves = new Dictionary<(int, int), Nave>();
		foreach (Nave n in NavesParadasEm(zona))
		{
			(int nx, int ny) = CatalogoDeObras.Celula(n.X, n.Y);
			if (Math.Abs(nx - cx0) <= alcance && Math.Abs(ny - cy0) <= alcance) naves.TryAdd((nx, ny), n);
		}

		int cederam = 0;
		for (int dy = -alcance; dy <= alcance; dy++)
			for (int dx = -alcance; dx <= alcance; dx++)
			{
				int cx = cx0 + dx, cy = cy0 + dy;
				if (cx < 0 || cy < 0 || cx >= mapa.Width || cy >= mapa.Height) continue;

				double distancia = Vec2.Distance(mapa.CentroDaCelula(cx, cy), onde);
				if (distancia > raioPx) continue;
				double fracao = distancia / raioPx;
				double chega = forca * KiContraCorpo.FracaoDaExplosao(fracao);

				// QUEM OCUPA A CELULA RESPONDE POR ELA -- a ordem do soco.
				if (obras.Remove((cx, cy), out Obra? obra))
				{
					double antes = obra.Armadura;
					Estragar(obra, chega, null);
					if (obra.Armadura < antes) cederam++;
					continue;
				}
				if (naves.Remove((cx, cy), out Nave? nave)) { EstragarNave(nave, chega, null); continue; }
				if (BlocoEm(zona, cx, cy) is { } bloco)
				{
					if (DerrubarBlocoSeAguenta(bloco, chega, autor)) cederam++;
					continue;
				}

				if (chega < Empurrao.ResistenciaPadrao) continue;
				if (mapa.NaBorda(cx, cy) || mapa.EhAgua(cx, cy) || mapa.EhNuvem(cx, cy)) continue;

				double chance = mapa.BlockedCell(cx, cy)
					? KiContraCorpo.ChanceDeParedeNaExplosao
					: colossal ? KiContraCorpo.ChanceDeChaoNaExplosaoColossal(fracao) : KiContraCorpo.ChanceDeChaoNaExplosao(fracao);
				if (_rng.NextDouble() >= chance) continue;
				if (DerrubarCelula(zona, cx, cy)) cederam++;
			}

		CelulasQuebradasPorKiDeTeste += cederam;
		return cederam;
	}

	/// <summary>Quantas celulas de cenario o ki derrubou neste processo (a batida e a explosao). So pra bancada (`--v021teste`).</summary>
	internal int CelulasQuebradasPorKiDeTeste;

	/// <summary>
	/// A obra que ocupa uma celula, se houver.
	///
	/// A conta e a MESMA do `AplicarColisaoDasObras` (`CatalogoDeObras.Celula`), e tem que ser: se
	/// as duas divergirem meio tile, existe uma celula que bloqueia por causa de uma obra e onde
	/// nenhum soco a encontra.
	/// </summary>
	private Obra? ObraNaCelula(ZoneKey zona, int cx, int cy) => _noChao.FirstOrDefault(o =>
	{
		if (!o.Zona.Equals(zona)) return false;
		(int ox, int oy) = CatalogoDeObras.Celula(o.X, o.Y);
		return ox == cx && oy == cy;
	});

	/// <summary>
	/// A NAVE PARADA que ocupa uma celula. Irma do <see cref="ObraNaCelula"/>, e com a MESMA conta de
	/// celula pelo mesmo motivo: se as duas divergirem meio tile, existe uma celula que bloqueia por
	/// causa da nave e onde nenhum soco a encontra.
	///
	/// O CRIVO E A `ZoneKey` INTEIRA (`NavesParadasEm`) e nao o nome -- e o mesmo motivo de sempre
	/// neste sistema: socar o chao de um planeta gerado nao pode acertar a nave de um planeta
	/// homonimo do outro lado da galaxia. A `Obra` acima ainda filtra por nome, e ainda esta errada.
	/// </summary>
	private Nave? NaveNaCelula(ZoneKey zona, int cx, int cy) => NavesParadasEm(zona).FirstOrDefault(n =>
	{
		(int ox, int oy) = CatalogoDeObras.Celula(n.X, n.Y);
		return ox == cx && oy == cy;
	});

	/// <summary>
	/// A celula de um ponto, com o deslocamento dos PES -- a mesma conta do `DerrubarCenario`.
	///
	/// Existe como funcao porque ela agora tem tres chamadores, e meia celula de diferenca entre
	/// eles e um soco que atravessa a parede sem tocar nela.
	/// </summary>
	private static (int Cx, int Cy) CelulaDoPonto(Vec2 p) => (
		(int)Math.Floor(p.X / ZoneCollision.TileSize),
		(int)Math.Floor((p.Y + MoveRules.FeetOffsetY) / ZoneCollision.TileSize));

	/// <summary>`--socoteste`: nasce colado na parede mais proxima, virado pra ela.</summary>
	private bool _nascerNaParede;

	/// <summary>
	/// `--semduro`: o boot NAO le o `.duro`, ou seja o mundo volta a ser o de ANTES deste conserto.
	/// Existe pra a bancada poder fotografar o defeito do dono sem apagar arquivo nenhum do disco --
	/// ver a nota junto do `CarregarDuro` em `GameServer.CarregarZonas`.
	/// </summary>
	private bool _semDuro;

	/// <summary>
	/// BANCADA: poe o corpo encostado no cenario mais proximo, olhando pra ele.
	///
	/// Existe porque o caso de teste e chato de montar a mao: o campo da Terra nao tem parede
	/// perto do spawn, e o planeta gerado ESCAVA uma clareira em volta do pouso -- ou seja, os dois
	/// lugares onde uma bancada nasce sao justamente os dois sem nada pra socar. Sem isto, provar
	/// que socar cenario funciona depende de alguem andar ate achar um muro.
	///
	/// Anda em aneis a partir do corpo, igual a busca de clareira do gerador, e para no primeiro
	/// tile que bloqueia, que NAO e borda do mundo e que NAO e indestrutivel -- as duas recusas
	/// respondem antes de olhar forca, entao nascer de frente pra uma delas testaria a recusa e nao
	/// a quebra. A segunda entrou junto com o `.duro`: sem ela, um teste em Arconia ou no Templo
	/// escolheria uma costura de `/turf/Other/Blank` e a bancada reprovaria com "40 socos e a parede
	/// continua de pe" -- que ali e o comportamento CERTO, e nao uma falha.
	/// </summary>
	private void EncostarNaParede(ServerPlayer pl)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(pl.Zone);
		if (mapa == null) { GD.PushWarning("[server] BANCADA: sem mapa pra achar parede"); return; }

		const int T = ZoneCollision.TileSize;
		(int cx0, int cy0) = CelulaDoPonto(pl.Pos);

		for (int r = 1; r < 60; r++)
			for (int dy = -r; dy <= r; dy++)
				for (int dx = -r; dx <= r; dx++)
				{
					if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;   // so a casca do anel
					int cx = cx0 + dx, cy = cy0 + dy;
					if (!mapa.BlockedCell(cx, cy) || mapa.NaBorda(cx, cy)
						|| mapa.Indestrutivel(cx, cy)) continue;
					// NEM ARVORE: ela bloqueia como parede e deixou de cair como parede (`SocarArvore`) -- esta
					// bancada mede o LIMIAR do turf, e a arvore cede ate pra quem nao o alcanca.
					if (ArvoreDePe(pl.Zone, cx, cy)) continue;

					// UM TILE AO SUL DELA, OLHANDO PRO NORTE: e a unica combinacao em que a celula
					// da frente (`MeleeArea.Frente`) cai exatamente na parede.
					pl.Pos = new Vec2(cx * T + T / 2f, (cy + 1) * T + T / 2f - MoveRules.FeetOffsetY);
					pl.Facing = Facing.North;
					GD.Print($"[server] BANCADA: {pl.Name} nasce colado na parede em ({cx},{cy})");
					MartelarComOSoco(pl, cx, cy);
					MartelarNoDuro(pl, mapa);
					MartelarNaObra(pl);
					return;
				}

		GD.PushWarning("[server] BANCADA: nao achei parede em 60 tiles");
	}

	/// <summary>
	/// BANCADA: O CONTRA-EXEMPLO -- socar o que NAO PODE cair, e cobrar que ele fique de pe.
	///
	/// ============================ POR QUE ELA E OBRIGATORIA, E NAO UM EXTRA ============================
	/// Porque o defeito que ela guarda e o que o dono relatou, e ele e INVISIVEL numa bancada que so
	/// mede quebra: "a parede caiu no 3o soco" fica verde tanto no mundo certo quanto no mundo em que
	/// TUDO cai, inclusive o vazio. A unica prova de que o `destroyable = 0` chegou ao servidor e
	/// bater numa celula dura e ela CONTINUAR la -- e a bancada tem que exigir isso, senao a proxima
	/// vez que o `.duro` deixar de ser lido (manifesto reescrito sem a chave, pipeline nao rodado, o
	/// `CarregarDuro` recusando calado por tamanho errado) tudo segue verde.
	///
	/// E a mesma licao ja escrita neste arquivo pro caso oposto: "ver FALHA no caso certo treina quem
	/// le o log a ignorar o log". Aqui o caso certo e a parede AGUENTAR.
	/// ==================================================================================================
	///
	/// A celula dura mais proxima pode estar longe (na Terra as costuras de vazio ficam nas beiradas
	/// do desenho), entao o corpo e TELEPORTADO pra junto dela -- honesto pelo mesmo motivo do
	/// <see cref="MartelarNaObra"/>: o que se mede e a RECUSA, e nao se da pra andar ate la.
	///
	/// NAO ACHAR NENHUMA NAO E FALHA: tres zonas do jogo (Makyo_Star, Inbetween_Realm, Void) nao tem
	/// typepath indestrutivel nenhum, e uma zona gerada por semente nao tem `.duro`.
	/// </summary>
	private void MartelarNoDuro(ServerPlayer pl, ZoneCollision mapa)
	{
		if (!mapa.TemDuro)
		{
			GD.Print("[server] BANCADA: esta zona nao tem plano de indestrutivel -- nada a provar aqui");
			return;
		}

		const int T = ZoneCollision.TileSize;
		(int cx0, int cy0) = CelulaDoPonto(pl.Pos);

		for (int r = 1; r < 200; r++)
			for (int dy = -r; dy <= r; dy++)
				for (int dx = -r; dx <= r; dx++)
				{
					if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;   // so a casca do anel
					int cx = cx0 + dx, cy = cy0 + dy;

					// DURA, QUE BLOQUEIA, E FORA DA BEIRADA: as tres condicoes juntas. A beirada sai
					// porque ela ja tem a recusa DELA (`NaBorda`), e provar a guarda velha nao prova a
					// nova -- era exatamente esse engano que deixava o miolo do Templo cair.
					if (!mapa.BlockedCell(cx, cy) || mapa.NaBorda(cx, cy) || !mapa.Indestrutivel(cx, cy))
						continue;
					// E COM CHAO LIVRE AO SUL, senao nao ha de onde socar.
					if (mapa.BlockedCell(cx, cy + 1)) continue;

					pl.Pos = new Vec2(cx * T + T / 2f, (cy + 1) * T + T / 2f - MoveRules.FeetOffsetY);
					pl.Facing = Facing.North;
					GD.Print($"[server] BANCADA: socando o INDESTRUTIVEL em ({cx},{cy}) -- "
							 + $"BP {pl.Ficha.expressedBP:0} (resistencia {Empurrao.ResistenciaPadrao})");

					for (int i = 1; i <= 40; i++)
					{
						if (!SocarCenario(pl))
						{
							GD.PushWarning($"[server] BANCADA: FALHA -- o soco nao acha a celula dura "
										   + $"em ({cx},{cy})");
							return;
						}
						if (!mapa.BlockedCell(cx, cy))
						{
							GD.PushError($"[server] BANCADA: FALHA -- a celula INDESTRUTIVEL em "
										 + $"({cx},{cy}) caiu no {i}o soco. O `destroyable = 0` do DM "
										 + "nao chegou ao servidor: confira o `.duro` da zona e o "
										 + "`CarregarDuro` do boot.");
							return;
						}
					}

					GD.Print($"[server] BANCADA: a celula INDESTRUTIVEL em ({cx},{cy}) aguentou 40 "
							 + "socos, e devia mesmo -- e o `destroyable = 0` do original");
					return;
				}

		GD.Print("[server] BANCADA: nao achei celula dura socavel em 200 tiles");
	}

	/// <summary>
	/// BANCADA: a OUTRA metade -- socar uma obra, que cai por armadura e nao por limiar.
	///
	/// Sao dois sistemas (ver <see cref="Armadura"/>) e um teste que so exercita o turf deixaria o
	/// caminho da arvore e da bancada sem nenhuma prova. Aqui o corpo e teleportado pra junto da
	/// obra mais proxima da zona -- teleportar e honesto porque o que se testa e o ESTRAGO, e nao
	/// se da pra andar ate la.
	/// </summary>
	private void MartelarNaObra(ServerPlayer pl)
	{
		Obra? alvo = _noChao
			.Where(o => o.Zona.Equals(pl.Zone))
			.OrderBy(o => (o.X - pl.Pos.X) * (o.X - pl.Pos.X) + (o.Y - pl.Pos.Y) * (o.Y - pl.Pos.Y))
			.FirstOrDefault();
		if (alvo == null) { GD.Print("[server] BANCADA: esta zona nao tem obra pra socar"); return; }

		string nome = _obras?.Get(alvo.Tipo)?.Nome ?? alvo.Tipo;
		int id = alvo.Id;
		const int T = ZoneCollision.TileSize;

		(int ox, int oy) = CatalogoDeObras.Celula(alvo.X, alvo.Y);
		pl.Pos = new Vec2(ox * T + T / 2f, (oy + 1) * T + T / 2f - MoveRules.FeetOffsetY);
		pl.Facing = Facing.North;

		GD.Print($"[server] BANCADA: socando {nome} (#{id}) em ({ox},{oy}) -- "
				 + $"armadura {alvo.ArmaduraMax:0.##}, piso {Armadura.Piso(alvo.ArmaduraMax):0.##}, "
				 + $"BP {pl.Ficha.expressedBP:0}");

		for (int i = 1; i <= 40; i++)
		{
			if (!SocarCenario(pl))
			{
				GD.PushWarning($"[server] BANCADA: FALHA -- o soco nao acha {nome} em ({ox},{oy})");
				return;
			}
			if (_noChao.All(o => o.Id != id))
			{
				GD.Print($"[server] BANCADA: {nome} caiu no {i}o soco "
						 + $"(previsto {Armadura.Pancadas(alvo.ArmaduraMax, pl.Ficha.expressedBP)})");
				return;
			}
		}

		GD.PushWarning($"[server] BANCADA: FALHA -- 40 socos e {nome} continua de pe "
					   + $"(armadura {alvo.Armadura:0.##}/{alvo.ArmaduraMax:0.##})");
	}

	/// <summary>
	/// BANCADA: soca a parede da frente ate ela cair, e conta quantas tentativas foram.
	///
	/// ============================ POR QUE O ROBO NAO SERVE AQUI ============================
	/// O robo de soco ANDA e VIRA sozinho, e a direcao do corpo vem do cliente -- ou seja, meio
	/// segundo depois de nascer colado na parede ele ja esta de lado e socando o vazio. Foi o que
	/// aconteceu na primeira tentativa: 45 golpes, 42 "erros", nenhum encostou em cenario.
	///
	/// Entao a bancada chama a FUNCAO DE VERDADE (<see cref="SocarCenario"/>), como o
	/// `MartelarABorda` ja faz com a destruicao por arremesso. Um atalho de teste que nao passa
	/// pelo codigo de producao testa o atalho.
	///
	/// O NUMERO ESPERADO E ~3: a chance por soco e 34%, entao a media e 1/0,34. Ver dez tentativas
	/// sem quebrar seria sinal de que a celula da frente nao e a que se acha que e.
	/// </summary>
	private void MartelarComOSoco(ServerPlayer pl, int cx, int cy)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(pl.Zone);
		if (mapa == null) return;

		// FRACO DEMAIS NAO E FALHA, E A REGRA. `Resistance` e um LIMIAR: abaixo dele a parede nao
		// cede nunca, por mais socos que levem. Um personagem recem-criado sorteia BP em volta de
		// 20, entao os dois lados desta linha acontecem de verdade -- e ver "FALHA" no caso certo
		// treina quem le o log a ignorar o log.
		bool alcanca = pl.Ficha.expressedBP >= Empurrao.ResistenciaPadrao;

		for (int i = 1; i <= 40; i++)
		{
			if (!SocarCenario(pl))
			{
				GD.PushWarning($"[server] BANCADA: FALHA -- o soco nao acha a parede em ({cx},{cy}) "
							   + $"olhando {pl.Facing} de ({pl.Pos.X:0},{pl.Pos.Y:0})");
				return;
			}

			if (!mapa.BlockedCell(cx, cy))
			{
				GD.Print(alcanca
					? $"[server] BANCADA: a parede em ({cx},{cy}) caiu no {i}o soco "
					  + $"(BP {pl.Ficha.expressedBP:0} >= resistencia {Empurrao.ResistenciaPadrao})"
					: $"[server] BANCADA: FALHA -- a parede caiu com BP {pl.Ficha.expressedBP:0}, "
					  + $"abaixo da resistencia {Empurrao.ResistenciaPadrao}");
				return;
			}
		}

		GD.Print(alcanca
			? $"[server] BANCADA: FALHA -- 40 socos com BP {pl.Ficha.expressedBP:0} e a parede em "
			  + $"({cx},{cy}) continua de pe"
			: $"[server] BANCADA: a parede em ({cx},{cy}) AGUENTOU 40 socos, e devia mesmo -- "
			  + $"BP {pl.Ficha.expressedBP:0} nao alcanca a resistencia {Empurrao.ResistenciaPadrao}");
	}

	/// <summary>
	/// AS OBRAS FRAGEIS NO CAMINHO DE UM CORPO ARREMESSADO.
	///
	/// E o `for(var/obj/O in get_step(target,dir)) if(O.fragile) O.takeDamage(pow)` do
	/// `Movement Effects.dm:74-76`: o voo estraga o que atravessa, com a MESMA forca com que
	/// derruba parede.
	///
	/// ============================ PELA CAIXA DOS PES, E NAO PELO PONTO DELES ============================
	/// Esta sonda olhava UMA celula, a do ponto dos pes -- o defeito que o `DerrubarOQueBarraOsPes` consertou pro
	/// muro, e aqui ele era pior. Quem PARA o corpo e o `MoveRules.Occupied`, pelas quatro quinas, e uma obra DENSA
	/// barra (`AplicarColisaoDasObras`). Na amostra em que a quina encosta nela, o ponto dos pes ainda esta 5 px
	/// (norte/sul) ou 8 px (leste/oeste) fora: a obra NAO apanhava, o laco lia "resistiu", e o corpo se arrebentava
	/// numa bancada de armadura 1 que ficava de pe. Com a amostra de ~10,7 px isso acontecia quase metade das vezes
	/// num eixo e tres em quatro no outro, conforme a FASE de onde o voo comecou -- e a obra RASPADA DE LADO (a quina
	/// na coluna dela, o ponto dos pes na vizinha) nao apanhava em fase nenhuma. Quem mede e a familia 12 da
	/// `--kbteste`.
	///
	/// A CAIXA E DIVERGENCIA DECLARADA, a mesma do muro: o `get_step` do DM e UM turf, e aqui o corpo anda por pixel
	/// e a caixa pode tocar duas colunas. Quem para o corpo e a caixa, entao quem apanha tem de ser o que a caixa
	/// toca (`CelulasDaCaixa`) -- senao existe obra que barra sem nunca levar a pancada.
	///
	/// UMA PANCADA POR TRAVESSIA: so na amostra em que a caixa ENTRA na celula -- a que ela toca em
	/// <paramref name="ate"/> e nao tocava em <paramref name="de"/>, a amostra anterior. E o `get_step` de novo: o
	/// turf em que o corpo VAI entrar, olhado uma vez por passo. A sonda antiga batia a CADA amostra com o ponto dos
	/// pes na celula (tres: 32 px de celula, ~10,7 px de amostra), e pelas quinas seriam quatro ou cinco. Numa obra
	/// erguida por jogador (armadura = teto de BP de quem ergueu, `buildable.dm:414`) jogada por alguem do mesmo
	/// nivel, e a diferenca entre ficar com 75% -- uma pancada, o DM -- e ir ao chao. A entrada nao pede estado
	/// nenhum: o voo e reto, entao cada celula entra na caixa UMA vez por arremesso.
	///
	/// NA PRIMEIRA AMOSTRA DO VOO, o que "ja tocava" e SO a celula do ponto dos pes -- o turf do proprio corpo, o
	/// `loc` do DM --, e nao a caixa inteira de partida. O `get_step` olha o turf da FRENTE ja no primeiro passo, e a
	/// caixa desce 5 px abaixo dos pes e se abre 8 px pros lados: comparando com a caixa inteira, a obra da frente que
	/// ela ja encostava no instante do golpe nunca "entrava" e passava ilesa debaixo de um corpo que a atravessou de
	/// ponta a ponta (cena C da familia 12 da `--kbteste`). O que fica ATRAS nao apanha por isso: a amostra (~10,7 px)
	/// e maior que as meias medidas da caixa, entao na primeira amostra a caixa ja saiu das celulas de tras.
	///
	/// "FRAGIL" AQUI E O QUE O `Estragar` E O `EstragarNave` NAO RECUSAM -- os funis do soco (`SocarCenario`), com
	/// as recusas deles (a porta da Sala do Tempo, a armadura infinita do Enma, o pod sem casco). O `fragile` do DM
	/// nao e extraido; a divida e a mesma do soco, e mora la.
	///
	/// E A NAVE PARADA APANHA: `obj/Spacepod` (`PlanetTech.dm:47`), `obj/Rocketship` (:244) e a Capital Ship
	/// (`ShipVessel.dm:82`) sao `fragile = 1`, e o `takeDamage` do voo nao passa pelo crivo de dono do
	/// `verb/Destroy` (`ShipVessel.dm:243-245`) -- por isso o `autor` vai nulo nos dois funis. O
	/// `DerrubarOQueBarraOsPes` ja tratava a celula da nave como a da obra (nao e turf pra cair); faltava ela apanhar.
	/// ======================================================================================================
	/// </summary>
	/// <param name="de">A amostra ANTERIOR do laco do voo (o `andado`); na primeira, onde o corpo estava.</param>
	/// <param name="ate">A amostra de agora.</param>
	/// <param name="comecoDoVoo">E a primeira amostra do arremesso: o que "ja tocava" e so a celula dos pes.</param>
	private void EstragarObrasNoCaminho(ServerPlayer pl, Vec2 de, Vec2 ate, bool comecoDoVoo)
	{
		(int x0, int y0, int x1, int y1) = CelulasDaCaixa(ate);
		(int ax0, int ay0, int ax1, int ay1) = CelulasDaCaixa(de);
		if (comecoDoVoo)
		{
			(int fx, int fy) = CelulaDoPonto(de);   // o turf do proprio corpo -- ver o cabecalho
			(ax0, ay0, ax1, ay1) = (fx, fy, fx, fy);
		}
		for (int cy = y0; cy <= y1; cy++)
			for (int cx = x0; cx <= x1; cx++)
			{
				if (cx >= ax0 && cx <= ax1 && cy >= ay0 && cy <= ay1) continue;   // ja tocava: nao e a entrada
				if (ObraNaCelula(pl.Zone, cx, cy) is { } o) Estragar(o, pl.ForcaDoVoo, null);
				if (NaveNaCelula(pl.Zone, cx, cy) is { } n) EstragarNave(n, pl.ForcaDoVoo, null);
			}
	}
}
