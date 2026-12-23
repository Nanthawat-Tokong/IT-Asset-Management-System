FROM maven:3.9-eclipse-temurin-21 AS build
WORKDIR /build
COPY pom.xml .
RUN mvn -q -B dependency:go-offline
COPY src ./src
# Tests need Docker (Testcontainers) and run in CI / locally, not inside the image build.
RUN mvn -q -B -DskipTests package

FROM eclipse-temurin:21-jre
# JasperReports lays text out through AWT, which needs fontconfig and FreeType even in headless mode.
# apt-get upgrade picks up the OS security fixes published since the base image was built.
RUN apt-get update && apt-get upgrade -y && apt-get install -y --no-install-recommends fontconfig libfreetype6 \
    && rm -rf /var/lib/apt/lists/*
RUN useradd --system --no-create-home reports
WORKDIR /app
COPY --from=build /build/target/report-service-*.jar app.jar
USER reports
# The heap may use three quarters of the memory the container is given (the JVM default is a quarter).
ENV JAVA_TOOL_OPTIONS="-Djava.awt.headless=true -XX:MaxRAMPercentage=75"
# No EXPOSE and no published port: only the API, on the Docker network, can reach this service.
ENTRYPOINT ["java", "-jar", "/app/app.jar"]
