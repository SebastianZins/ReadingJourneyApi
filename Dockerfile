FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ReadingJourneyApi/ReadingJourneyApi.csproj ReadingJourneyApi/
RUN dotnet restore ReadingJourneyApi/ReadingJourneyApi.csproj
COPY ReadingJourneyApi/ ReadingJourneyApi/
RUN dotnet publish ReadingJourneyApi/ReadingJourneyApi.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
LABEL org.opencontainers.image.source="https://github.com/SebastianZins/ReadingJourneyApi"
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys && chown -R app:app /home/app/.aspnet
COPY --from=build /publish/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "ReadingJourneyApi.dll"]
