# Monitor de /health de WorkSpaceManager que abre incidentes en Jira
FROM alpine:3.22
RUN apk add --no-cache bash curl jq coreutils tzdata \
 && adduser -D -u 10001 monitor \
 && mkdir /state && chown monitor /state
COPY --chmod=755 monitor.sh /usr/local/bin/monitor.sh
USER monitor
ENTRYPOINT ["/usr/local/bin/monitor.sh"]
